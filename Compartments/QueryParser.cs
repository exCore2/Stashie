using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Stashie.Classes;

namespace Stashie.Compartments;

// Reverses QueryCompiler. Recognized atoms become structured leaves; anything else becomes
// a Raw leaf, so Parse(x) is total and Compile(Parse(x)) is always a valid, equivalent query.
public static class QueryParser
{
    public static ConditionNode Parse(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return new ConditionNode { Kind = "And" };
        return ParseExpr(query.Trim());
    }

    // orExpr := andExpr ("||" andExpr)*   (|| is lowest precedence, like C#)
    private static ConditionNode ParseExpr(string s)
    {
        var parts = SplitTopLevel(s, "||");
        if (parts.Count == 1) return ParseAnd(parts[0]);
        var node = new ConditionNode { Kind = "Or", Children = [] };
        foreach (var p in parts) node.Children.Add(ParseAnd(p));
        return node;
    }

    // andExpr := atom ("&&" atom)*
    private static ConditionNode ParseAnd(string s)
    {
        var parts = SplitTopLevel(s, "&&");
        if (parts.Count == 1) return ParseAtom(parts[0]);
        var node = new ConditionNode { Kind = "And", Children = [] };
        foreach (var p in parts) node.Children.Add(ParseAtom(p));
        return node;
    }

    // atom := "(" orExpr ")" | leaf
    private static ConditionNode ParseAtom(string s)
    {
        s = s.Trim();
        var inner = StripOuterParens(s);
        return inner != null ? ParseExpr(inner) : ParseLeaf(s);
    }

    // Split on the 2-char operator at paren depth 0, ignoring matches inside double-quoted
    // strings (\" and \\ escapes respected). Returns trimmed parts (>=1).
    private static List<string> SplitTopLevel(string s, string op)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        bool inStr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == '"') inStr = false;
                continue;
            }
            if (c == '"') { inStr = true; continue; }
            if (c == '(') { depth++; continue; }
            if (c == ')') { depth--; continue; }
            if (depth == 0 && c == op[0] && i + 1 < s.Length && s[i + 1] == op[1])
            {
                parts.Add(s.Substring(start, i - start).Trim());
                i++;
                start = i + 1;
            }
        }
        parts.Add(s.Substring(start).Trim());
        return parts;
    }

    // If s is wrapped by exactly one balanced paren pair, return the inside; else null.
    private static string StripOuterParens(string s)
    {
        if (s.Length < 2 || s[0] != '(' || s[^1] != ')') return null;
        int depth = 0;
        bool inStr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == '"') inStr = false;
                continue;
            }
            if (c == '"') { inStr = true; continue; }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0 && i != s.Length - 1) return null;
            }
        }
        return s.Substring(1, s.Length - 2).Trim();
    }

    private static readonly Regex RxStat = new(@"^ItemStats\.GetValueOrDefault\(GameStat\.([A-Za-z0-9_]+)\)\s*>=\s*(-?\d+)$");
    private static readonly Regex RxModVal = new(@"^FindMods\(""((?:[^""\\]|\\.)*)""\)\.Any\(Values\[(\d+)\]\s*>=\s*(-?\d+)\)$");
    private static readonly Regex RxModHas = new(@"^FindMods\(""((?:[^""\\]|\\.)*)""\)\.Any\(\)$");
    private static readonly Regex RxContains = new(@"^([A-Za-z0-9_.]+)\.Contains\(""((?:[^""\\]|\\.)*)""\)$");
    private static readonly Regex RxNeg = new(@"^!\s*([A-Za-z0-9_.]+)$");
    private static readonly Regex RxBare = new(@"^([A-Za-z0-9_.]+)$");
    private static readonly Regex RxBinary = new(@"^([A-Za-z0-9_.]+)\s*(==|!=|>=|<=|>|<)\s*(.+)$");

    private static ConditionNode ParseLeaf(string s)
    {
        s = s.Trim();
        ConditionNode n;
        if ((n = TryStat(s)) != null) return n;
        if ((n = TryModVal(s)) != null) return n;
        if ((n = TryModHas(s)) != null) return n;
        if ((n = TryContains(s)) != null) return n;
        if ((n = TryBool(s)) != null) return n;
        if ((n = TryBinary(s)) != null) return n;
        return new ConditionNode { Kind = "Leaf", Raw = s };
    }

    private static ConditionNode TryStat(string s)
    {
        var m = RxStat.Match(s);
        if (!m.Success) return null;
        return new ConditionNode { Kind = "Leaf", Mod = new ModRef {
            MatchByStat = true, Mode = "Value",
            GameStats = [m.Groups[1].Value],
            Threshold = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) } };
    }

    private static ConditionNode TryModVal(string s)
    {
        var m = RxModVal.Match(s);
        if (!m.Success) return null;
        return new ConditionNode { Kind = "Leaf", Mod = new ModRef {
            Mode = "Value", MatchToken = Unescape(m.Groups[1].Value),
            ValueIndex = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
            Threshold = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) } };
    }

    private static ConditionNode TryModHas(string s)
    {
        var m = RxModHas.Match(s);
        if (!m.Success) return null;
        return new ConditionNode { Kind = "Leaf", Mod = new ModRef {
            Mode = "Has", MatchToken = Unescape(m.Groups[1].Value) } };
    }

    private static ConditionNode TryContains(string s)
    {
        var m = RxContains.Match(s);
        if (!m.Success) return null;
        var def = AttributeCatalog.FindByDsl(m.Groups[1].Value);
        if (def == null || def.Kind != AttrKind.String) return null;
        return new ConditionNode { Kind = "Leaf", Attribute = def.Key, Operator = "contains",
            Value = Unescape(m.Groups[2].Value) };
    }

    private static ConditionNode TryBool(string s)
    {
        var neg = RxNeg.Match(s);
        if (neg.Success)
        {
            var d = AttributeCatalog.FindByDsl(neg.Groups[1].Value);
            if (d != null && d.Kind == AttrKind.Bool)
                return new ConditionNode { Kind = "Leaf", Attribute = d.Key, Operator = "notHas" };
            return null;
        }
        var bare = RxBare.Match(s);
        if (bare.Success)
        {
            var d = AttributeCatalog.FindByDsl(bare.Groups[1].Value);
            if (d != null && d.Kind == AttrKind.Bool)
                return new ConditionNode { Kind = "Leaf", Attribute = d.Key, Operator = "has" };
        }
        return null;
    }

    private static ConditionNode TryBinary(string s)
    {
        var m = RxBinary.Match(s);
        if (!m.Success) return null;
        var def = AttributeCatalog.FindByDsl(m.Groups[1].Value);
        if (def == null) return null;
        var op = m.Groups[2].Value;
        var rhs = m.Groups[3].Value.Trim();

        switch (def.Kind)
        {
            case AttrKind.String:
                if ((op == "==" || op == "!=") && rhs.Length >= 2 && rhs[0] == '"' && rhs[^1] == '"')
                    return new ConditionNode { Kind = "Leaf", Attribute = def.Key, Operator = op,
                        Value = Unescape(rhs.Substring(1, rhs.Length - 2)) };
                return null;
            case AttrKind.Enum:
                var em = Regex.Match(rhs, "^" + Regex.Escape(def.EnumType) + @"\.([A-Za-z0-9_]+)$");
                if (em.Success)
                    return new ConditionNode { Kind = "Leaf", Attribute = def.Key, Operator = op,
                        Value = em.Groups[1].Value };
                return null;
            case AttrKind.Number:
                if (Regex.IsMatch(rhs, @"^-?\d+$"))
                    return new ConditionNode { Kind = "Leaf", Attribute = def.Key, Operator = op, Value = rhs };
                return null;
            default:
                return null;
        }
    }

    // Reverse of QueryCompiler.Escape: turn \" -> " and \\ -> \ (consume the backslash).
    private static string Unescape(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length) { sb.Append(s[++i]); continue; }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }
}

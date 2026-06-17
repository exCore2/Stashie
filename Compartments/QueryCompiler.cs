using System.Collections.Generic;
using System.Linq;
using Stashie.Classes;

namespace Stashie.Compartments;

public static class QueryCompiler
{
    public static string Compile(ConditionNode node)
    {
        if (node == null) return "";

        if (node.Kind == "And" || node.Kind == "Or")
        {
            var sep = node.Kind == "And" ? " && " : " || ";
            var parts = node.Children
                .Select(c => WrapChild(c, node.Kind))
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();
            return string.Join(sep, parts);
        }

        return CompileLeaf(node);
    }

    // Validity check via the same loader the engine uses. Returns (ok, error).
    public static (bool ok, string error) Validate(string rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return (false, "empty query");
        try
        {
            var q = ItemFilterLibrary.ItemQuery.Load(rawQuery);
            return (!q.FailedToCompile, q.FailedToCompile ? "failed to compile" : null);
        }
        catch (System.Exception ex)
        {
            return (false, ex.Message);
        }
    }

    // A child group needs parentheses so precedence is unambiguous; leaves never do.
    private static string WrapChild(ConditionNode child, string parentKind)
    {
        var s = Compile(child);
        if (string.IsNullOrEmpty(s)) return s;
        var isGroup = child.Kind == "And" || child.Kind == "Or";
        return isGroup ? $"({s})" : s;
    }

    private static string CompileLeaf(ConditionNode n)
    {
        if (!string.IsNullOrEmpty(n.Raw)) return n.Raw;
        if (n.Mod != null) return CompileMod(n.Mod);

        var def = AttributeCatalog.Find(n.Attribute);
        if (def == null) return "";

        switch (def.Kind)
        {
            case AttrKind.String:
                return n.Operator == "contains"
                    ? $"{def.Dsl}.Contains(\"{Escape(n.Value)}\")"
                    : $"{def.Dsl} {n.Operator} \"{Escape(n.Value)}\"";
            case AttrKind.Number:
                return $"{def.Dsl} {n.Operator} {n.Value}";
            case AttrKind.Enum:
                return $"{def.Dsl} {n.Operator} {def.EnumType}.{n.Value}";
            case AttrKind.Bool:
                return n.Operator == "notHas" ? $"!{def.Dsl}" : def.Dsl;
            default:
                return "";
        }
    }

    private static string CompileMod(ModRef m)
    {
        if (m.MatchByStat)
        {
            var stat = m.GameStats != null && m.GameStats.Length > 0 ? m.GameStats[0] : "";
            // IFL's query language is Dynamic LINQ, not C#: GetValueOrDefault (a System.Collections
            // extension) isn't registered and won't resolve, but the indexer does. ItemStats is IFL's
            // DefaultDictionary (missing keys read 0), so the bare indexer is also eval-safe.
            return $"ItemStats[GameStat.{stat}] >= {m.Threshold}";
        }

        if (m.Mode == "Has")
            return $"FindMods(\"{Escape(m.MatchToken)}\").Any()";

        return $"FindMods(\"{Escape(m.MatchToken)}\").Any(Values[{m.ValueIndex}] >= {m.Threshold})";
    }

    private static string Escape(string s) =>
        (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
}

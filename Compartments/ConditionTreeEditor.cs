using System;
using System.Collections.Generic;
using System.Linq;
using ImGuiNET;
using Stashie.Classes;
using Stashie.Ui;
using Vector2N = System.Numerics.Vector2;

namespace Stashie.Compartments;

// Recursive ImGui editor over a ConditionNode tree. Structural mutations are deferred:
// each frame records at most one PendingOp and applies it after the render pass.
public static class ConditionTreeEditor
{
    public static ConditionNode ActiveGroup;   // focused target for scanner '+'

    private enum OpKind { None, Delete, WrapAnd, WrapOr, Convert, Ungroup, Move, Replace }
    private static OpKind _op;
    private static ConditionNode _opNode;
    private static ConditionNode _opDest;

    public static ConditionNode NewAttributeLeaf() =>
        new() { Kind = "Leaf", Attribute = AttributeCatalog.All[0].Key,
                Operator = AttributeCatalog.All[0].Operators[0], Value = "" };

    public static void ValidateActive(ConditionNode root)
    {
        if (root == null) { ActiveGroup = null; return; }
        if (ActiveGroup == null || !ConditionTreeOps.IsGroup(ActiveGroup) ||
            !ConditionTreeOps.Contains(root, ActiveGroup))
            ActiveGroup = root;
    }

    // Returns true if the tree changed (caller recompiles).
    public static bool Draw(ConditionNode root)
    {
        ValidateActive(root);
        _op = OpKind.None; _opNode = null; _opDest = null;

        var changed = DrawNode(root, root);

        if (_op != OpKind.None && _opNode != null)
            changed |= ApplyPending(root);

        ValidateActive(root);
        return changed;
    }

    private static ConditionNode Parent(ConditionNode root, ConditionNode n) =>
        ConditionTreeOps.BuildParentMap(root).GetValueOrDefault(n);

    private static bool ApplyPending(ConditionNode root)
    {
        switch (_op)
        {
            case OpKind.Delete:  return ConditionTreeOps.Delete(root, _opNode);
            case OpKind.Convert: ConditionTreeOps.Convert(_opNode); return true;
            case OpKind.Ungroup: return ConditionTreeOps.Ungroup(root, _opNode);
            case OpKind.Move:    return ConditionTreeOps.Move(root, _opNode, _opDest);
            case OpKind.WrapAnd:
            case OpKind.WrapOr:
            {
                var p = Parent(root, _opNode);
                if (p == null) return false;
                return ConditionTreeOps.Wrap(p, _opNode, _op == OpKind.WrapAnd ? "And" : "Or") != null;
            }
            case OpKind.Replace:
                return ConditionTreeOps.Replace(root, _opNode, _opDest);
            default: return false;
        }
    }

    private static bool DrawNode(ConditionNode node, ConditionNode root) =>
        ConditionTreeOps.IsGroup(node) ? DrawGroup(node, root) : DrawLeaf(node, root);

    private static bool DrawGroup(ConditionNode group, ConditionNode root)
    {
        var changed = false;
        var isActive = ReferenceEquals(group, ActiveGroup);
        var isOr = group.Kind == "Or";

        if (isActive) ImGui.PushStyleColor(ImGuiCol.Border, Controls.Accent);
        ImGui.BeginChild("grp", new Vector2N(0, 0),
            ImGuiChildFlags.Border | ImGuiChildFlags.AutoResizeY);

        Controls.StatusDot(true);
        ImGui.SameLine();
        ImGui.TextColored(isOr ? Controls.AttrColor(AttrKind.Enum) : Controls.Accent,
            isOr ? "Any of" : "All of");
        ImGui.SameLine();
        ImGui.TextDisabled(isOr ? "(OR)" : "(AND)");

        ImGui.SameLine();
        if (ImGui.SmallButton(isActive ? "* target" : "o target")) ActiveGroup = group;

        ImGui.SameLine();
        if (ImGui.SmallButton("menu")) ImGui.OpenPopup("grpmenu");
        if (ImGui.BeginPopup("grpmenu"))
        {
            if (ImGui.MenuItem(isOr ? "Convert to AND" : "Convert to OR")) { _op = OpKind.Convert; _opNode = group; }
            DrawMoveMenu(group, root);
            var canUngroup = ConditionTreeOps.CanUngroup(root, group);
            if (ImGui.MenuItem("Ungroup", "", false, canUngroup)) { _op = OpKind.Ungroup; _opNode = group; }
            if (Parent(root, group) != null && ImGui.MenuItem("Delete group")) { _op = OpKind.Delete; _opNode = group; }
            ImGui.EndPopup();
        }

        ImGui.Indent();
        for (var i = 0; i < group.Children.Count; i++)
        {
            ImGui.PushID(i);
            if (DrawNode(group.Children[i], root)) changed = true;
            ImGui.PopID();
        }

        if (ImGui.SmallButton("+ condition")) { group.Children.Add(NewAttributeLeaf()); ActiveGroup = group; changed = true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("+ group")) { group.Children.Add(new ConditionNode { Kind = "Or", Children = [NewAttributeLeaf()] }); changed = true; }
        ImGui.Unindent();

        ImGui.EndChild();
        if (isActive) ImGui.PopStyleColor();
        return changed;
    }

    // Builds the "Move to" submenu listing every group except the node's own subtree.
    private static void DrawMoveMenu(ConditionNode node, ConditionNode root)
    {
        if (!ImGui.BeginMenu("Move to")) return;
        var groups = ConditionTreeOps.Groups(root);
        for (var gi = 0; gi < groups.Count; gi++)
        {
            var g = groups[gi];
            if (ConditionTreeOps.Contains(node, g)) continue;   // self or descendant
            var label = (ReferenceEquals(g, root) ? "root" : (g.Kind == "Or" ? "Any of" : "All of")) + $" #{gi}";
            if (ImGui.MenuItem(label)) { _op = OpKind.Move; _opNode = node; _opDest = g; }
        }
        ImGui.EndMenu();
    }

    private static bool DrawLeaf(ConditionNode leaf, ConditionNode root)
    {
        if (leaf.Raw != null) return DrawRawLeaf(leaf, root);

        var changed = false;
        Controls.StatusDot(true);
        ImGui.SameLine();

        if (leaf.Mod != null) changed |= DrawModFields(leaf);
        else changed |= DrawAttrFields(leaf);

        ImGui.SameLine();
        if (ImGui.SmallButton("menu")) ImGui.OpenPopup("leafmenu");
        if (ImGui.BeginPopup("leafmenu"))
        {
            if (ImGui.MenuItem("Wrap in AND")) { _op = OpKind.WrapAnd; _opNode = leaf; }
            if (ImGui.MenuItem("Wrap in OR"))  { _op = OpKind.WrapOr;  _opNode = leaf; }
            DrawMoveMenu(leaf, root);
            if (ImGui.MenuItem("Delete")) { _op = OpKind.Delete; _opNode = leaf; }
            ImGui.EndPopup();
        }
        return changed;
    }

    private static bool DrawRawLeaf(ConditionNode leaf, ConditionNode root)
    {
        var changed = false;
        Controls.StatusDot(null);
        ImGui.SameLine();
        ImGui.TextColored(Controls.Warn, "raw");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220);
        var v = leaf.Raw ?? "";
        if (ImGui.InputText("##raw", ref v, 500)) { leaf.Raw = v; changed = true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("try parse")) { _op = OpKind.Replace; _opNode = leaf; _opDest = QueryParser.Parse(leaf.Raw ?? ""); }
        ImGui.SameLine();
        if (ImGui.SmallButton("menu")) ImGui.OpenPopup("rawmenu");
        if (ImGui.BeginPopup("rawmenu"))
        {
            DrawMoveMenu(leaf, root);
            if (ImGui.MenuItem("Delete")) { _op = OpKind.Delete; _opNode = leaf; }
            ImGui.EndPopup();
        }
        return changed;
    }

    private static bool DrawModFields(ConditionNode leaf)
    {
        var changed = false;
        ImGui.TextColored(Controls.CategoryColor(ChipCategory.Mod), $"mod: {leaf.Mod.Display}");
        ImGui.SameLine();
        var hasMode = leaf.Mod.Mode == "Has";
        if (ImGui.Checkbox("has-only", ref hasMode)) { leaf.Mod.Mode = hasMode ? "Has" : "Value"; changed = true; }
        if (leaf.Mod.Mode == "Value")
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(120);
            var t = leaf.Mod.Threshold;
            var min = leaf.Mod.Min ?? 0;
            var max = leaf.Mod.Max ?? (t > 0 ? t * 2 : 100);
            if (ImGui.SliderInt("##thr", ref t, min, max)) { leaf.Mod.Threshold = t; changed = true; }
        }
        if (leaf.Mod.GameStats is { Length: > 0 })
        {
            ImGui.SameLine();
            var stat = leaf.Mod.MatchByStat;
            if (ImGui.Checkbox("by stat", ref stat)) { leaf.Mod.MatchByStat = stat; changed = true; }
        }
        return changed;
    }

    private static bool DrawAttrFields(ConditionNode leaf)
    {
        var changed = false;
        var defs = AttributeCatalog.All;
        var attrIdx = Math.Max(0, defs.FindIndex(d => d.Key == leaf.Attribute));
        var attrNames = defs.Select(d => d.Key).ToArray();

        ImGui.SetNextItemWidth(130);
        if (ImGui.Combo("##attr", ref attrIdx, attrNames, attrNames.Length))
        {
            leaf.Attribute = defs[attrIdx].Key;
            leaf.Operator = defs[attrIdx].Operators[0];
            changed = true;
        }
        var def = defs[attrIdx];

        ImGui.SameLine();
        var opIdx = Math.Max(0, Array.IndexOf(def.Operators, leaf.Operator));
        ImGui.SetNextItemWidth(90);
        if (ImGui.Combo("##op", ref opIdx, def.Operators, def.Operators.Length))
        { leaf.Operator = def.Operators[opIdx]; changed = true; }

        if (def.Kind != AttrKind.Bool)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(140);
            if (def.Kind == AttrKind.Enum)
            {
                var values = def.EnumValues ?? [];
                var vIdx = Array.IndexOf(values, leaf.Value);
                // Freshly added or just-switched-to-enum conditions carry Value "" (or a stale
                // non-enum string), so the combo shows EnumValues[0] while Value stays empty and
                // the query compiles to "ItemRarity." with no member. Persist the displayed
                // default so it's a real value; this also self-heals such conditions in old
                // configs the moment they're opened in the builder.
                if (vIdx < 0 && values.Length > 0)
                {
                    vIdx = 0;
                    leaf.Value = values[0];
                    changed = true;
                }
                if (values.Length > 0 && ImGui.Combo("##val", ref vIdx, values, values.Length))
                { leaf.Value = values[vIdx]; changed = true; }
            }
            else
            {
                var v = leaf.Value ?? "";
                if (ImGui.InputText("##val", ref v, 200)) { leaf.Value = v; changed = true; }
            }
        }
        return changed;
    }
}

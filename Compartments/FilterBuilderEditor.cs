using System;
using System.Collections.Generic;
using System.Linq;
using ImGuiNET;
using ItemFilterLibrary;
using Stashie.Classes;
using Stashie.Ui;
using static Stashie.StashieCore;
using Vector2N = System.Numerics.Vector2;

namespace Stashie.Compartments;

public static class FilterBuilderEditor
{
    private static int _selectedGroup = -1;
    private static int _selectedFilter = -1;
    private static bool _rawMode;
    private static string _chipSearch = "";
    private static bool _catalogPruned;

    public static void EnsureIds()
    {
        var parent = Main.Settings.CurrentFilterOptions?.ParentMenu;
        if (parent == null) return;
        foreach (var g in parent)
        foreach (var f in g.Filters)
            if (string.IsNullOrEmpty(f.Id))
                f.Id = Guid.NewGuid().ToString("N");
    }

    // Entry point used by DrawSettings. Wraps the three-pane editor in the scoped theme.
    public static void Draw()
    {
        if (!_catalogPruned) { AttributeCatalog.ProbeAndPrune(); _catalogPruned = true; }
        EnsureIds();
        var parent = Main.Settings.CurrentFilterOptions?.ParentMenu;
        if (parent == null) return;

        StashieTheme.Push();
        try
        {
            // Each column is its own scroll container so a long groups/filters list scrolls
            // independently instead of pushing the whole window (which would scroll the filter
            // and scanner panes out of view). Bound the panes to the remaining visible height;
            // height 0 children would expand to content and re-couple the scrolling, so use an
            // explicit height. Reserve one line for the pinned section header drawn above each
            // pane, and floor it so a tiny/near-bottom window can't collapse the panes.
            var headerHeight = ImGui.GetTextLineHeightWithSpacing();
            var bodyHeight = ImGui.GetContentRegionAvail().Y - headerHeight;
            if (bodyHeight < 150f) bodyHeight = 150f;
            var paneSize = new Vector2N(0, bodyHeight);

            ImGui.Columns(3, "stashie_editor_cols", true);

            ImGui.TextDisabled("GROUPS / FILTERS");
            if (ImGui.BeginChild("col_tree", paneSize, ImGuiChildFlags.None))
                DrawTree(parent);
            ImGui.EndChild();
            ImGui.NextColumn();

            ImGui.TextDisabled("FILTER");
            if (ImGui.BeginChild("col_builder", paneSize, ImGuiChildFlags.None))
                DrawBuilder(parent);
            ImGui.EndChild();
            ImGui.NextColumn();

            ImGui.TextDisabled("SCANNER");
            if (ImGui.BeginChild("col_scanner", paneSize, ImGuiChildFlags.None))
                DrawScanner();
            ImGui.EndChild();

            ImGui.Columns(1);
        }
        finally
        {
            StashieTheme.Pop();
        }
    }

    // Group headers are tinted so they read as containers; filters stay default-colored and indented.
    private static readonly System.Numerics.Vector4 GroupColor = new(0.55f, 0.78f, 1f, 1f);

    private static void DrawTree(List<FilterEditor.ParentMenu> parent)
    {
        for (var gi = 0; gi < parent.Count; gi++)
        {
            ImGui.PushID(gi);
            var group = parent[gi];
            var groupLabel = string.IsNullOrWhiteSpace(group.MenuName) ? $"Group {gi + 1}" : group.MenuName;
            var filterCount = group.Filters?.Count ?? 0;

            ImGui.PushStyleColor(ImGuiCol.Text, GroupColor);
            var open = ImGui.TreeNodeEx($"{groupLabel}  ({filterCount})", ImGuiTreeNodeFlags.DefaultOpen);
            ImGui.PopStyleColor();

            ImGui.SameLine();
            if (ImGui.ArrowButton("gup", ImGuiDir.Up) && gi > 0)
            {
                (parent[gi - 1], parent[gi]) = (parent[gi], parent[gi - 1]);
                if (_selectedGroup == gi) _selectedGroup = gi - 1;
                else if (_selectedGroup == gi - 1) _selectedGroup = gi;
                if (open) ImGui.TreePop();
                ImGui.PopID();
                break;
            }
            ImGui.SameLine();
            if (ImGui.ArrowButton("gdown", ImGuiDir.Down) && gi < parent.Count - 1)
            {
                (parent[gi + 1], parent[gi]) = (parent[gi], parent[gi + 1]);
                if (_selectedGroup == gi) _selectedGroup = gi + 1;
                else if (_selectedGroup == gi + 1) _selectedGroup = gi;
                if (open) ImGui.TreePop();
                ImGui.PopID();
                break;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("x##delgroup"))
            {
                parent.RemoveAt(gi);
                if (_selectedGroup == gi) { _selectedGroup = -1; _selectedFilter = -1; }
                else if (_selectedGroup > gi) _selectedGroup--;
                if (open) ImGui.TreePop();
                ImGui.PopID();
                break;
            }

            if (open)
            {
                group.Filters ??= [];
                ImGui.Indent();
                for (var fi = 0; fi < group.Filters.Count; fi++)
                {
                    ImGui.PushID(fi);
                    var f = group.Filters[fi];

                    if (ImGui.ArrowButton("fup", ImGuiDir.Up) && fi > 0)
                    {
                        (group.Filters[fi - 1], group.Filters[fi]) = (group.Filters[fi], group.Filters[fi - 1]);
                        if (_selectedGroup == gi && _selectedFilter == fi) _selectedFilter = fi - 1;
                        else if (_selectedGroup == gi && _selectedFilter == fi - 1) _selectedFilter = fi;
                        ImGui.PopID();
                        break;
                    }
                    ImGui.SameLine();
                    if (ImGui.ArrowButton("fdown", ImGuiDir.Down) && fi < group.Filters.Count - 1)
                    {
                        (group.Filters[fi + 1], group.Filters[fi]) = (group.Filters[fi], group.Filters[fi + 1]);
                        if (_selectedGroup == gi && _selectedFilter == fi) _selectedFilter = fi + 1;
                        else if (_selectedGroup == gi && _selectedFilter == fi + 1) _selectedFilter = fi;
                        ImGui.PopID();
                        break;
                    }
                    ImGui.SameLine();
                    if (ImGui.SmallButton("x"))
                    {
                        group.Filters.RemoveAt(fi);
                        if (_selectedGroup == gi && _selectedFilter == fi) _selectedFilter = -1;
                        else if (_selectedGroup == gi && _selectedFilter > fi) _selectedFilter--;
                        ImGui.PopID();
                        break;
                    }

                    ImGui.SameLine();
                    var label = string.IsNullOrWhiteSpace(f.FilterName) ? $"Filter {fi + 1}" : f.FilterName;
                    if (ImGui.Selectable(label, _selectedGroup == gi && _selectedFilter == fi))
                    {
                        _selectedGroup = gi;
                        _selectedFilter = fi;
                        // Round-trip: if there's a raw query but no usable tree (legacy/hand-written),
                        // parse it so the builder is editable. Otherwise keep the stored tree, then
                        // normalize to a group root so it can be edited/appended (see EnsureGroupRoot).
                        if (!HasConditions(f.Conditions) && !string.IsNullOrEmpty(f.RawQuery))
                            f.Conditions = QueryParser.Parse(f.RawQuery);
                        f.Conditions = EnsureGroupRoot(f.Conditions);
                        _rawMode = false;
                        ConditionTreeEditor.ActiveGroup = f.Conditions;
                    }
                    ImGui.PopID();
                }
                if (ImGui.SmallButton("+ filter"))
                {
                    group.Filters.Add(new FilterEditor.Filter { Id = Guid.NewGuid().ToString("N"),
                        FilterName = "", RawQuery = "", Conditions = new ConditionNode { Kind = "And" } });
                }
                ImGui.Unindent();
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
        if (ImGui.Button("+ group"))
        {
            parent.Add(new FilterEditor.ParentMenu { MenuName = "", Filters = [] });
        }
    }

    private static FilterEditor.Filter Selected(List<FilterEditor.ParentMenu> parent)
    {
        if (_selectedGroup < 0 || _selectedGroup >= parent.Count) return null;
        var g = parent[_selectedGroup];
        if (_selectedFilter < 0 || _selectedFilter >= g.Filters.Count) return null;
        return g.Filters[_selectedFilter];
    }

    // A structured tree is "usable" only if it's a leaf or a group with children. An empty
    // group ({Kind:"And", Children:[]}) counts as absent so a RawQuery-only filter opens in raw.
    private static bool HasConditions(ConditionNode n) =>
        n != null && (n.Kind == "Leaf" || (n.Children != null && n.Children.Count > 0));

    // The builder's "+ condition"/"+ group" controls and the scanner '+' both add into a *group*
    // root. But a single-condition query (legacy or hand-written) parses to a bare Leaf, and a
    // stored tree can be a Leaf/Raw root too. With a leaf root the tree offers no way to add
    // siblings, "Wrap in AND" on the root is a no-op (the root has no parent), and appending puts
    // children on a Leaf — which QueryCompiler.CompileLeaf ignores, so the addition is silently
    // lost. Wrap any non-group root in an And so it's always an editable container; this also
    // self-heals such trees in old configs the moment they're selected. Compile({And,[x]}) ==
    // Compile(x), so the engine query (RawQuery) is unchanged. EnsureGroupRoot(null) yields an
    // empty And, covering the no-tree case.
    private static ConditionNode EnsureGroupRoot(ConditionNode node)
    {
        if (node == null) return new ConditionNode { Kind = "And" };
        if (node.Kind == "And" || node.Kind == "Or") return node;
        return new ConditionNode { Kind = "And", Children = [node] };
    }

    // ImGui.Separator() spans the whole window inside the legacy Columns layout, bleeding lines
    // across the other panes. This draws a divider limited to the current column's width.
    private static void ColumnSeparator()
    {
        ImGui.Spacing();
        var dl = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        var w = ImGui.GetContentRegionAvail().X;
        dl.AddLine(p, new Vector2N(p.X + w, p.Y), ImGui.GetColorU32(ImGuiCol.Separator));
        ImGui.Dummy(new Vector2N(0, 3));
    }

    private static void Recompile(FilterEditor.Filter f)
    {
        if (f.Conditions == null) return;
        var q = QueryCompiler.Compile(f.Conditions);
        var (ok, _) = QueryCompiler.Validate(q);
        if (ok) f.RawQuery = q;   // keep last-good on failure
        f._lastCompileOk = ok;
        f._lastCompiled = q;
    }

    private static void DrawBuilder(List<FilterEditor.ParentMenu> parent)
    {
        var f = Selected(parent);
        if (f == null) { ImGui.TextWrapped("Select a filter on the left, or add one."); return; }

        var group = parent[_selectedGroup];
        var gname = group.MenuName ?? "";
        if (ImGui.InputText("Group name", ref gname, 200)) group.MenuName = gname;

        var name = f.FilterName ?? "";
        if (ImGui.InputText("Filter name", ref name, 200)) f.FilterName = name;

        // Stash tab combo (id-keyed). Names come from StashTabNamesByIndex (built elsewhere).
        var names = Main.StashTabNamesByIndex ?? [];
        if (!Main.Settings.FilterTabById.TryGetValue(f.Id, out var node))
        {
            node = new ListIndexNode { Value = "Ignore", Index = -1 };
            Main.Settings.FilterTabById[f.Id] = node;
        }
        var sel = node.Index + 1;
        if (names.Length > 0 && ImGui.Combo("Stash tab", ref sel, names, names.Length))
        {
            node.Index = sel - 1;
            node.Value = names[sel];
        }

        ImGui.Checkbox("Affinity", ref f.Affinity);
        ImGui.SameLine();
        ImGui.Checkbox("Shifting", ref f.Shifting);

        ImGui.SameLine();
        if (ImGui.Button(_rawMode ? "Builder" : "</> Raw"))
        {
            if (_rawMode) { f.Conditions = QueryParser.Parse(f.RawQuery ?? ""); Recompile(f); }
            _rawMode = !_rawMode;
        }

        ColumnSeparator();

        if (_rawMode)
        {
            ImGui.TextDisabled("Edit the compiled query directly. 'Builder' re-parses it into the tree.");
            var raw = f.RawQuery ?? "";
            if (ImGui.InputTextMultiline("##raw", ref raw, 15000, new Vector2N(0, 120),
                    ImGuiInputTextFlags.AllowTabInput))
            {
                f.RawQuery = raw;   // tree is rebuilt from this when leaving raw mode
            }
            return;
        }

        if (ConditionTreeEditor.Draw(f.Conditions = EnsureGroupRoot(f.Conditions)))
            Recompile(f);
        ColumnSeparator();
        ImGui.TextDisabled("PREVIEW");
        ImGui.TextWrapped(f._lastCompiled ?? f.RawQuery ?? "");
        if (f._lastCompileOk == false)
            ImGui.TextColored(new System.Numerics.Vector4(1, 0.4f, 0.4f, 1), "query failed to compile — last good kept");
    }

    private static void DrawScanner()
    {
        ImGui.TextWrapped($"Hover an item and press [{Main.Settings.ScannerGrabHotkey.Value}] to grab it.");
        if (ImGui.SmallButton($"Clear pool ({ItemScanner.Pool.Count})")) ItemScanner.ClearPool();

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##chipsearch", "search...", ref _chipSearch, 100);

        var parent = Main.Settings.CurrentFilterOptions?.ParentMenu;
        var canAdd = parent != null && Selected(parent) != null;
        if (!canAdd)
            ImGui.TextColored(new System.Numerics.Vector4(1f, 0.7f, 0.3f, 1f), "select a filter to add to");

        var sel = parent != null ? Selected(parent) : null;
        if (sel?.Conditions != null)
        {
            ConditionTreeEditor.ValidateActive(sel.Conditions);
            var g = ConditionTreeEditor.ActiveGroup;
            var word = g == sel.Conditions ? "root" : (g.Kind == "Or" ? "Any of (OR)" : "All of (AND)");
            ImGui.TextDisabled("adding to:");
            ImGui.SameLine();
            ImGui.TextColored(Controls.Accent, word);
            if (g != sel.Conditions && ImGui.SmallButton("^ root")) ConditionTreeEditor.ActiveGroup = sel.Conditions;
        }

        ColumnSeparator();
        ImGui.TextDisabled("GRABBED ITEMS");
        if (ItemScanner.Pool.Count == 0)
            ImGui.TextWrapped("Pool is empty. Hover an item in-game and press the grab key.");

        for (var i = 0; i < ItemScanner.Pool.Count; i++)
        {
            ImGui.PushID(i);
            DrawGrabbedCard(ItemScanner.Pool[i], canAdd, out var remove);
            ImGui.PopID();
            if (remove) { ItemScanner.Pool.RemoveAt(i); break; }
        }

        ColumnSeparator();
        if (ImGui.CollapsingHeader("Inventory (auto-scan)"))
        {
            List<Chip> chips;
            try { chips = ItemScanner.BuildInventoryChips(); }
            catch (Exception ex) { ImGui.TextWrapped($"scan error: {ex.Message}"); return; }
            DrawChipList(chips, canAdd);
        }
    }

    // One bordered card per grabbed item: header + attribute quick-adds + mod rows.
    private static void DrawGrabbedCard(GrabbedItem item, bool canAdd, out bool remove)
    {
        remove = false;

        // Render the FROZEN snapshot captured at grab time — never re-read the live entity here.
        // Re-reading a picked-up item's reused memory slot was the source of the flickering huge
        // values and the "<unknown>" scramble; ItemScanner.RefreshPool keeps this list current only
        // while the source entity is still valid, then freezes it for good.
        var chips = item.Chips ?? [];

        var className = chips.FirstOrDefault(c => c.Category == ChipCategory.Class)?.Display;
        var baseName = chips.FirstOrDefault(c => c.Category == ChipCategory.Base)?.Display;
        var header = !string.IsNullOrEmpty(baseName) && !string.IsNullOrEmpty(className)
            ? $"{baseName}  -  {className}"
            : (string.IsNullOrEmpty(baseName) ? className : baseName);

        ImGui.BeginChild("card", new Vector2N(0, 0), ImGuiChildFlags.Border | ImGuiChildFlags.AutoResizeY);

        ImGui.PushStyleColor(ImGuiCol.Text, GroupColor);
        ImGui.TextUnformatted(string.IsNullOrEmpty(header) ? "(item)" : header);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        if (ImGui.SmallButton("x")) remove = true;

        // Nothing readable yet: the game hasn't loaded this item's data. The card self-heals
        // once it does — pick the item up or move closer in-game to force the load.
        if (chips.Count == 0)
        {
            ImGui.TextDisabled("loading item data... (pick it up / move closer in-game)");
            ImGui.EndChild();
            return;
        }

        // Info line: rarity + flags + sockets as text.
        var meta = chips.Where(c => c.Category is ChipCategory.Rarity or ChipCategory.Flag or ChipCategory.Socket)
                        .Select(c => c.Display).ToList();
        if (meta.Count > 0) ImGui.TextDisabled(string.Join("  -  ", meta));

        // Attribute quick-adds (Class, Base, Rarity, flags, sockets), one row each.
        foreach (var c in chips.Where(c => c.Category is not (ChipCategory.Mod or ChipCategory.Stat) && MatchesSearch(c)))
        {
            ImGui.PushID(c.DedupKey);
            if (AddButton("+", canAdd)) AddChipToSelected(c);
            ImGui.SameLine();
            ImGui.TextUnformatted(AttrLabel(c));
            ImGui.PopID();
        }

        // Rich stats (the tooltip's augmented header block): Item Level, Quality, Map tier/rarity/
        // quantity/pack size, and aggregated GameStats. Each adds a ">= current value" condition.
        var stats = chips.Where(c => c.Category == ChipCategory.Stat && MatchesSearch(c)).ToList();
        if (stats.Count > 0) ImGui.TextDisabled("stats");
        foreach (var c in stats)
        {
            ImGui.PushID(c.DedupKey);
            if (AddButton("+", canAdd)) AddChipToSelected(c);
            ImGui.SameLine();
            ImGui.TextUnformatted(c.Display);
            ImGui.SameLine();
            if (c.Mod is { MatchByStat: true })
                ImGui.TextDisabled($">= {c.Mod.Threshold}");
            else if (!string.IsNullOrEmpty(c.Value))
                ImGui.TextDisabled($"{c.Operator} {c.Value}");
            ImGui.PopID();
        }

        var mods = chips.Where(c => c.Category == ChipCategory.Mod && MatchesSearch(c)).ToList();
        if (mods.Count > 0) ImGui.TextDisabled("mods");
        foreach (var c in mods)
        {
            ImGui.PushID(c.DedupKey);
            if (AddButton("+", canAdd)) AddChipToSelected(c);
            ImGui.SameLine();
            ImGui.TextUnformatted(c.Display);
            if (c.Mod is { Mode: "Value" })
            {
                ImGui.SameLine();
                ImGui.TextDisabled($">= {c.Mod.Threshold}");
            }
            ImGui.PopID();
        }

        ImGui.EndChild();
    }

    // Flat categorized chip list, used for the collapsed inventory section.
    private static void DrawChipList(List<Chip> chips, bool canAdd)
    {
        ChipCategory? last = null;
        foreach (var chip in chips)
        {
            if (!MatchesSearch(chip)) continue;
            if (last != chip.Category)
            {
                ImGui.TextDisabled(chip.Category.ToString());
                last = chip.Category;
            }
            ImGui.PushID(chip.DedupKey);
            if (AddButton(chip.Display, canAdd)) AddChipToSelected(chip);
            ImGui.PopID();
        }
    }

    private static bool AddButton(string label, bool enabled)
    {
        if (!enabled) ImGui.BeginDisabled();
        var clicked = ImGui.SmallButton(label);
        if (!enabled) ImGui.EndDisabled();
        return clicked && enabled;
    }

    private static bool MatchesSearch(Chip c) =>
        string.IsNullOrEmpty(_chipSearch) ||
        (c.Display ?? "").Contains(_chipSearch, StringComparison.OrdinalIgnoreCase);

    private static string AttrLabel(Chip c) => c.Category switch
    {
        ChipCategory.Class => $"Class: {c.Display}",
        ChipCategory.Base => $"Base: {c.Display}",
        ChipCategory.Rarity => $"Rarity: {c.Display}",
        _ => c.Display
    };

    private static void AddChipToSelected(Chip chip)
    {
        var parent = Main.Settings.CurrentFilterOptions?.ParentMenu;
        if (parent == null) return;
        var f = Selected(parent);
        if (f == null) return;
        f.Conditions = EnsureGroupRoot(f.Conditions);   // never append onto a bare-leaf root
        ConditionTreeEditor.ValidateActive(f.Conditions);
        var target = ConditionTreeEditor.ActiveGroup ?? f.Conditions;

        var leaf = chip.Mod != null
            ? new ConditionNode { Kind = "Leaf", Mod = chip.Mod }
            : new ConditionNode { Kind = "Leaf", Attribute = chip.Attribute, Operator = chip.Operator, Value = chip.Value };

        target.Children.Add(leaf);
        _rawMode = false;
        Recompile(f);
    }
}

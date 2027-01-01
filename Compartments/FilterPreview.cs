using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using ItemFilterLibrary;
using static ExileCore2.PoEMemory.MemoryObjects.ServerInventory;
using static Stashie.StashieCore;
using Vector2N = System.Numerics.Vector2;

namespace Stashie.Compartments;

// Dry run: shows what stashing would do with each inventory item. Never clicks, presses keys or touches DropItems.
internal static class FilterPreview
{
    private class Row
    {
        public string Item;
        public string Path;
        public string Filter = "-";
        public string Result = "No matching filter";
        public string BaseName;
        public int StackCount;
        public bool WillStash;
    }

    private static List<Row> _rows;

    public static void Draw()
    {
        if (ImGui.Button("Preview filters"))
            Refresh();

        if (_rows == null)
            return;

        ImGui.SameLine();
        if (ImGui.Button("Clear preview"))
        {
            _rows = null;
            return;
        }

        ImGui.TextUnformatted(
            $"{_rows.Count(x => x.WillStash)} of {_rows.Count} items would be stashed. Click a path to copy it.");

        const ImGuiTableFlags flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
                                      ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY;

        if (!ImGui.BeginTable("StashiePreview", 4, flags, new Vector2N(0, 300)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Item");
        ImGui.TableSetupColumn("Path");
        ImGui.TableSetupColumn("Filter");
        ImGui.TableSetupColumn("Result");
        ImGui.TableHeadersRow();

        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            ImGui.PushID(i);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Item);

            ImGui.TableNextColumn();
            if (ImGui.Selectable(row.Path))
                ImGui.SetClipboardText(row.Path);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(row.Path.Replace("%", "%%"));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Filter);

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Result);

            ImGui.PopID();
        }

        ImGui.EndTable();
    }

    private static void Refresh()
    {
        _rows = [];

        try
        {
            var controller = Main.GameController;
            var inventories = controller.Game.IngameState.Data.ServerData.PlayerInventories;

            foreach (var invItem in inventories[0].Inventory.InventorySlotItems)
            {
                if (invItem.Item == null || invItem.Address == 0)
                    continue;

                var ignored = Utility.CheckIgnoreCells(invItem, (12, 5), Main.Settings.IgnoredCells);
                Add(new ItemData(invItem.Item, controller), ignored ? "Skipped: ignored cell" : null);
            }

            var expandedItems = inventories
                .FirstOrDefault(x => x is { Inventory: { InventSlot: InventorySlotE.ExpandedInventory1, ItemCount: > 0 } })
                ?.Inventory?.InventorySlotItems;

            if (expandedItems != null)
            {
                // Same visibility check as the real run
                var panelOpen = controller.IngameState.IngameUi?.OpenRightPanel?.GetChildAtIndex(5)
                    ?.GetChildAtIndex(37)?.IsVisible == true;

                foreach (var invItem in expandedItems.Where(x => x is { Item: not null }))
                    Add(new ItemData(invItem.Item, controller),
                        panelOpen ? null : "Skipped: expanded inventory not open");
            }

            if (Main.Settings.KeepHighestIDStack) KeepHighestStack("Scroll of Wisdom");
            if (Main.Settings.KeepHighestTPStack) KeepHighestStack("Portal Scroll");
        }
        catch (Exception e)
        {
            Main.LogError($"Stashie: preview failed: {e}");
        }
    }

    private static void Add(ItemData item, string skipReason)
    {
        var row = new Row
        {
            Item = string.IsNullOrEmpty(item.Name) ? item.BaseName ?? "?" : $"{item.Name} ({item.BaseName})",
            Path = item.Path ?? "",
            BaseName = item.BaseName,
            StackCount = item.StackInfo?.Count ?? 0
        };
        _rows.Add(row);

        if (skipReason != null)
        {
            row.Result = skipReason;
            return;
        }

        string ignoredMatch = null;

        foreach (var group in Main.currentFilter ?? [])
        foreach (var filter in group.Filters)
        {
            var name = $"{group.ParentMenuName} / {filter.FilterName}";

            try
            {
                if (!group.CompareItem(item, filter.CompiledQuery))
                    continue;
            }
            catch (Exception e)
            {
                Main.LogError($"Stashie: preview error in filter {name}: {e.Message}");
                continue;
            }

            // Filters set to Ignore are passed over, but worth showing when testing a rule
            if (!filter.AllowProcess)
            {
                ignoredMatch ??= name;
                continue;
            }

            var tab = filter.Affinity == true ? "current tab (affinity)" : filter.StashIndexNode.Value;
            row.Filter = name;
            row.Result = $"-> {tab}{(filter.Shifting == true ? ", holds Shift" : "")}";
            row.WillStash = true;
            return;
        }

        if (ignoredMatch == null)
            return;

        row.Filter = ignoredMatch;
        row.Result = "Matches, but tab is set to Ignore";
    }

    private static void KeepHighestStack(string baseName)
    {
        var kept = _rows.Where(x => x.WillStash && x.BaseName == baseName).MaxBy(x => x.StackCount);
        if (kept == null)
            return;

        kept.WillStash = false;
        kept.Result = "Kept: highest stack";
    }
}

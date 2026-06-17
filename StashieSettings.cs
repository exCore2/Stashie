using System.Collections.Generic;
using System.Drawing;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;
using Stashie.Classes;

namespace Stashie;

public class StashieSettings : ISettings
{
    public List<string> AllStashNames = [];
    public Dictionary<string, ListIndexNode> CustomFilterOptions = [];

    // Stash-tab assignment keyed by stable Filter.Id (migrated from CustomFilterOptions).
    public Dictionary<string, ListIndexNode> FilterTabById = [];

    [Menu("Filter File")] public ListNode FilterFile { get; set; } = new();

    [Menu("Stash Hotkey")] public HotkeyNode DropHotkey { get; set; } = Keys.F3;

    [JsonIgnore]
    [Menu("Debug Inspect Items", "Inspect inventory items as ItemFilterLibrary items.")]
    public ToggleNode InspectInventoryItems { get; set; } = new(false);

    [Menu("Extra Delay", "Delay to wait after each inventory clearing attempt(in ms).")]
    public RangeNode<int> ExtraDelay { get; set; } = new(25, 0, 2000);

    [Menu("Stashing Cancel Timer", "Time to wait while stashing before canceling (in ms).")]
    public RangeNode<int> StashingCancelTimer { get; set; } = new(2000, 0, 15000);

    [Menu("HoverItem Delay", "Delay used to wait between checks for the Hover item (in ms).")]
    public RangeNode<int> HoverItemDelay { get; set; } = new(25, 0, 2000);

    [Menu("StashItem Delay", "Delay used to wait after moving the mouse on an item to Stash until clicking it(in ms).")]
    public RangeNode<int> StashItemDelay { get; set; } = new(25, 0, 2000);

    [Menu("When done, go to tab.",
        "After Stashie has dropped all items to their respective tabs, then go to the set tab.")]
    public ToggleNode VisitTabWhenDone { get; set; } = new(false);

    [Menu("tab (index)")] public RangeNode<int> TabToVisitWhenDone { get; set; } = new(0, 0, 40);

    [Menu("Go back to the tab you were in prior to Stashing")]
    public ToggleNode BackToOriginalTab { get; set; } = new(false);

    [Menu("Keep Highest TP Scroll Stack")] public ToggleNode KeepHighestTPStack { get; set; } = new(false);

    [Menu("Keep Highest ID Scroll Stack")] public ToggleNode KeepHighestIDStack { get; set; } = new(false);

    [Menu("Enable Dynamic Ignore",
        "Middle-click an inventory item to lock it. Locked items are skipped when stashing and marked with a lock icon, no matter which cell they are in. Locks persist across restarts and are dropped automatically once the item is no longer in your inventory.")]
    public ToggleNode EnableDynamicIgnore { get; set; } = new(true);

    [Menu("Dynamic Ignore: Lock/Unlock Hotkey",
        "Hover an inventory item and press this to lock or unlock it. Default: middle mouse button.")]
    public HotkeyNode DynamicIgnoreHotkey { get; set; } = Keys.MButton;

    [Menu("Dynamic Ignore: Icon Tint", "Tints the lock icon. White shows the icon's original colors.")]
    public ColorNode DynamicIgnoreIconTint { get; set; } = new(Color.White);

    [Menu("Dynamic Ignore: Icon Size (% of cell)", "Lock icon edge length as a percentage of the item cell.")]
    public RangeNode<int> DynamicIgnoreIconSizePercent { get; set; } = new(30, 20, 100);

    [Menu("Dynamic Ignore: Icon Corner", "Which corner of the item cell the lock icon sits in.")]
    public ListNode DynamicIgnoreIconCorner { get; set; } = new() { Value = "Top-Right" };

    // Persisted set of locked item fingerprints. No [Menu] -> hidden from UI but serialized to
    // the plugin's settings JSON (like IgnoredCells). Self-pruned at stash time. See DynamicIgnore.
    public List<string> LockedItemFingerprints { get; set; } = new();

    [Menu("Scanner: Grab Hovered Item Hotkey",
        "In the Filter Editor, hover an item (inventory/stash/ground) and press this to add it to the discovery pool.")]
    public HotkeyNode ScannerGrabHotkey { get; set; } = Keys.V;

    public int[,] IgnoredCells { get; set; } = new int[5, 12];

    public int[,] IgnoredExpandedCells { get; set; } = new int[5, 4];

    public string ConfigLastSaved { get; set; } = "";
    public string ConfigLastSelected { get; set; } = "";

    public FilterEditor.FilterParent CurrentFilterOptions { get; set; } = new();

    public ToggleNode Enable { get; set; } = new(false);
}
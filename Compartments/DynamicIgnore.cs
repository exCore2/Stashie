using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ExileCore2;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared;
using Stashie.Classes;
using static Stashie.StashieCore;
using Color = System.Drawing.Color;
using Vector2 = System.Numerics.Vector2;

namespace Stashie.Compartments;

/// <summary>
/// Dynamic, mod-based item ignore. The user middle-clicks an inventory item to lock it;
/// locked items are skipped when stashing and marked with a lock icon. The locked set is
/// persisted on StashieSettings (serialized to the plugin's settings JSON) and self-pruned:
/// entries whose item is no longer in the inventory are dropped at the start of each stash run.
/// </summary>
internal static class DynamicIgnore
{
    /// <summary>Registered texture name for the lock icon (see Stashie.Initialise).</summary>
    public const string LockImageName = "stashie_lock";

    // Edge-detection state for the lock hotkey (so a held button toggles only once).
    private static bool _hotkeyWasDown;

    /// <summary>Clears all locks (e.g. if a manual reset is ever wired up).</summary>
    public static void Clear() => Main.Settings.LockedItemFingerprints.Clear();

    /// <summary>True if the item's fingerprint is currently locked.</summary>
    public static bool IsLocked(Entity itemEntity)
    {
        var locked = Main.Settings.LockedItemFingerprints;
        if (locked == null || locked.Count == 0)
            return false;

        var fingerprint = ItemFingerprint.Build(itemEntity);
        return fingerprint != null && locked.Contains(fingerprint);
    }

    /// <summary>Locks the item if unlocked, unlocks it if already locked.</summary>
    public static void Toggle(Entity itemEntity)
    {
        var fingerprint = ItemFingerprint.Build(itemEntity);
        if (fingerprint == null)
            return;

        var locked = Main.Settings.LockedItemFingerprints;
        if (locked.Contains(fingerprint))
            locked.RemoveAll(fp => fp == fingerprint); // unlock (dup-safe)
        else
            locked.Add(fingerprint);                   // lock
    }

    /// <summary>
    /// Drops any locked fingerprint whose item is not present in the given inventory.
    /// Called at the start of a stash run, when the inventory read is stable and complete.
    /// Skips pruning on an empty present-set (transient/garbage read) to avoid wiping all locks.
    /// </summary>
    public static void PruneToInventory(IEnumerable<ServerInventory.InventSlotItem> invItems)
    {
        var locked = Main.Settings.LockedItemFingerprints;
        if (locked == null || locked.Count == 0 || invItems == null)
            return;

        var present = new HashSet<string>();
        foreach (var invItem in invItems)
        {
            if (invItem?.Item == null || invItem.Address == 0)
                continue;

            var fingerprint = ItemFingerprint.Build(invItem.Item);
            if (fingerprint != null)
                present.Add(fingerprint);
        }

        if (present.Count == 0)
            return; // nothing legitimately present to reconcile against; keep locks.

        locked.RemoveAll(fp => !present.Contains(fp));
    }

    /// <summary>Called every Tick. Toggles the hovered item on a hotkey press edge.</summary>
    public static void HandleHotkey()
    {
        if (!Main.Settings.EnableDynamicIgnore)
            return;

        if (!IsInventoryOpen())
        {
            _hotkeyWasDown = false;
            return;
        }

        var key = Main.Settings.DynamicIgnoreHotkey.Value;
        var isDown = Input.IsKeyDown(key);
        var pressedThisFrame = isDown && !_hotkeyWasDown;
        _hotkeyWasDown = isDown;

        if (!pressedThisFrame)
            return;

        var hovered = GetHoveredInventoryItem();
        if (hovered?.Item != null)
            Toggle(hovered.Item);
    }

    /// <summary>Called every Render. Draws a lock icon on each locked inventory item.</summary>
    public static void DrawIcons()
    {
        if (!Main.Settings.EnableDynamicIgnore)
            return;

        var locked = Main.Settings.LockedItemFingerprints;
        if (locked == null || locked.Count == 0)
            return;

        if (!IsInventoryOpen())
            return;

        var invItems = GetInventorySlotItems();
        if (invItems == null)
            return;

        var tint = Main.Settings.DynamicIgnoreIconTint.Value;
        var sizePct = Main.Settings.DynamicIgnoreIconSizePercent.Value / 100f;
        var corner = Main.Settings.DynamicIgnoreIconCorner.Value;
        var hasImage = Main.Graphics.HasImage(LockImageName);

        foreach (var invItem in invItems)
        {
            if (invItem?.Item == null || invItem.Address == 0)
                continue;

            if (!IsLocked(invItem.Item))
                continue;

            var rect = ComputeIconRect(invItem.GetClientRect(), sizePct, corner);
            if (hasImage)
                Main.Graphics.DrawImage(LockImageName, rect, tint);
            else
                DrawFallbackLock(rect, tint);
        }
    }

    /// <summary>A square icon rect of <paramref name="pct"/> of the cell's shorter side, in a corner.</summary>
    private static RectangleF ComputeIconRect(RectangleF cell, float pct, string corner)
    {
        var side = Math.Min(cell.Width, cell.Height) * pct;
        const float inset = 1f;
        float x, y;
        switch (corner)
        {
            case "Top-Left":
                x = cell.Left + inset; y = cell.Top + inset; break;
            case "Bottom-Right":
                x = cell.Right - side - inset; y = cell.Bottom - side - inset; break;
            case "Bottom-Left":
                x = cell.Left + inset; y = cell.Bottom - side - inset; break;
            default: // "Top-Right"
                x = cell.Right - side - inset; y = cell.Top + inset; break;
        }

        return new RectangleF(x, y, side, side);
    }

    /// <summary>Primitive padlock (filled body + shackle arc) drawn when the PNG failed to load.</summary>
    private static void DrawFallbackLock(RectangleF r, Color color)
    {
        var bodyTop = r.Top + r.Height * 0.45f;
        var body = new RectangleF(r.Left, bodyTop, r.Width, r.Bottom - bodyTop);
        Main.Graphics.DrawBox(body, color);

        var shackleRadius = r.Width * 0.28f;
        var shackleCenter = new Vector2(r.Left + r.Width / 2f, bodyTop);
        Main.Graphics.DrawCircle(shackleCenter, shackleRadius, color, 2f);
    }

    private static bool IsInventoryOpen()
    {
        var panel = Main.GameController?.Game?.IngameState?.IngameUi?.InventoryPanel;
        return panel != null && panel.IsVisible;
    }

    internal static IList<ServerInventory.InventSlotItem> GetInventorySlotItems()
    {
        try
        {
            return Main.GameController.Game.IngameState.Data.ServerData
                .PlayerInventories[0].Inventory.InventorySlotItems;
        }
        catch
        {
            // ServerData can be transiently null/incomplete during zone/UI transitions.
            return null;
        }
    }

    internal static ServerInventory.InventSlotItem GetHoveredInventoryItem()
    {
        var invItems = GetInventorySlotItems();
        if (invItems == null)
            return null;

        // GetClientRect() is window-relative; the mouse position is screen-space.
        var windowOffset = Main.GameController.Window.GetWindowRectangle().TopLeft;
        var mouse = Input.MousePosition;

        foreach (var invItem in invItems)
        {
            if (invItem?.Item == null || invItem.Address == 0)
                continue;

            var rect = invItem.GetClientRect();
            rect.Offset(windowOffset.X, windowOffset.Y);

            if (rect.Contains(mouse))
                return invItem;
        }

        return null;
    }
}

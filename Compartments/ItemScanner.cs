using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2;                                       // Input
using ExileCore2.PoEMemory;                             // Element
using ExileCore2.PoEMemory.Elements.InventoryElements;  // NormalInventoryItem
using ExileCore2.PoEMemory.MemoryObjects;               // Entity, ItemMod
using ExileCore2.Shared.Enums;                          // ItemRarity
using ItemFilterLibrary;                                // ItemData
using Stashie.Classes;
using static Stashie.StashieCore;

namespace Stashie.Compartments;

public enum ChipCategory { Class, Base, Rarity, Stat, Flag, Socket, Mod }

public class Chip
{
    public ChipCategory Category;
    public string Display;        // shown on the chip
    public string Attribute;      // catalog key for non-mod chips (e.g. "ClassName")
    public string Operator;       // default operator for non-mod chips
    public string Value;          // default value for non-mod chips
    public ModRef Mod;            // populated for mod chips
    public string DedupKey;       // category + identity
}

public static class ItemScanner
{
    // Session-only pool of grabbed items (kept as ItemData snapshots).
    public static readonly List<ItemData> Pool = [];

    public static bool _grabKeyWasDown;

    public static void ClearPool() => Pool.Clear();

    // Edge-detected grab; call from Tick. Reads the hovered inventory item (reusing
    // DynamicIgnore) and adds an ItemData snapshot to the pool.
    public static void HandleGrabHotkey()
    {
        var key = Main.Settings.ScannerGrabHotkey.Value;
        var isDown = Input.IsKeyDown(key);
        var pressed = isDown && !_grabKeyWasDown;
        _grabKeyWasDown = isDown;
        if (!pressed) return;

        var hovered = DynamicIgnore.GetHoveredInventoryItem();
        if (hovered?.Item != null)
        {
            TryPool(hovered.Item);
            return;
        }

        // Fallback: non-inventory hovered element (stash/ground) via UIHover.
        TryPool(TryGetEntity(Main.GameController?.IngameState?.UIHover));
    }

    // Only pool entities that resolve to a real item. A non-item hover (e.g. a UI
    // element reinterpreted as an inventory item) yields an ItemData whose lazy stat
    // aggregation throws "duplicate DummyStatDisplayNothing" when chips are read, which
    // would otherwise blank the scanner — so reject it here.
    private static void TryPool(Entity ent)
    {
        if (ent == null || ent.Address == 0) return;
        try
        {
            var data = new ItemData(ent, Main.GameController);
            if (string.IsNullOrEmpty(data.Path) || !data.Path.Contains("Metadata/Items")) return;
            Pool.Add(data);
        }
        catch
        {
            // not a valid item
        }
    }

    private static Entity TryGetEntity(Element ui)
    {
        if (ui == null || ui.Address == 0) return null;
        try
        {
            var invItem = ui.AsObject<NormalInventoryItem>();
            return invItem?.Item;
        }
        catch
        {
            return null;
        }
    }

    // Deduped chips from the player's inventory only (the grabbed pool renders as cards).
    public static List<Chip> BuildInventoryChips()
    {
        var items = new List<ItemData>();
        try { items.AddRange(FilterManager.GetInventoryItems()); } catch { }
        return Dedup(items);
    }

    private static List<Chip> Dedup(IEnumerable<ItemData> items)
    {
        var byKey = new Dictionary<string, Chip>();
        foreach (var item in items)
        {
            if (item == null) continue;
            try
            {
                // Per-item isolation: a single unreadable item (transient memory read,
                // or IFL throwing on a malformed/dummy item) must not blank the whole pane.
                foreach (var chip in ChipsForItem(item))
                    byKey[chip.DedupKey] = chip;
            }
            catch
            {
                // skip this item, keep the chips already collected
            }
        }

        return byKey.Values
            .OrderBy(c => c.Category)
            .ThenBy(c => c.Display)
            .ToList();
    }

    // All chips for a single item, in render order (Class, Base, Rarity, flags, sockets, then mods).
    // Each section reads the live ItemData defensively: a freshly-encountered item whose Mods
    // component the game hasn't streamed into memory yet throws on the mod/rarity/flag reads.
    // Isolating each section means such a failure degrades only that section — the readable
    // sections still render, and the live ItemData fills in the rest on a later frame once the
    // game loads it (the same reason the card resolves after you pick the item up in-game).
    internal static IEnumerable<Chip> ChipsForItem(ItemData item)
    {
        var className = TryRead(() => item.ClassName);
        if (!string.IsNullOrEmpty(className))
            yield return new Chip { Category = ChipCategory.Class, Display = className,
                Attribute = "ClassName", Operator = "==", Value = className,
                DedupKey = "Class:" + className };

        var baseName = TryRead(() => item.BaseName);
        if (!string.IsNullOrEmpty(baseName))
            yield return new Chip { Category = ChipCategory.Base, Display = baseName,
                Attribute = "BaseName", Operator = "==", Value = baseName,
                DedupKey = "Base:" + baseName };

        // Rarity lives on the Mods component (like the mod list), so it resolves on the same
        // frame the mods do; Unknown means "not loaded / not applicable" — emit nothing then.
        // Only emit for the rarities the catalog supports (Normal/Magic/Rare/Unique, probe-
        // validated against the live IFL) so the "+" always compiles to a valid query; gems,
        // currency, etc. get no rarity chip (filter those by ClassName instead).
        var rarity = TryRead(() => item.Rarity, ItemRarity.Unknown);
        var rarityName = rarity.ToString();
        if (rarity != ItemRarity.Unknown &&
            AttributeCatalog.Find("Rarity")?.EnumValues?.Contains(rarityName) == true)
            yield return new Chip { Category = ChipCategory.Rarity, Display = rarityName,
                Attribute = "Rarity", Operator = "==", Value = rarityName,
                DedupKey = "Rarity:" + rarityName };

        // Rich header data (the tooltip's "augmented" block): Item Level, Quality, Map tier/rarity/
        // quantity/pack size, and aggregated GameStats (Item Rarity, Monster Rarity, Waystone Drop
        // Chance, Revives, ...). Isolated like the other sections so an unreadable item just yields
        // fewer chips and self-heals on a later frame.
        List<Chip> stats;
        try { stats = StatChips(item).ToList(); } catch { stats = []; }
        foreach (var chip in stats)
            yield return chip;

        List<(string key, string display)> flags;
        try { flags = BoolFlags(item).ToList(); } catch { flags = []; }
        foreach (var (key, display) in flags)
            yield return new Chip { Category = ChipCategory.Flag, Display = display,
                Attribute = key, Operator = "has", Value = null, DedupKey = "Flag:" + key };

        // PoE2 SocketData exposes SocketNumber only (no link size); emit a socket-count chip.
        var socket = TryRead(() => item.SocketInfo);
        if (socket != null && socket.SocketNumber > 0)
            yield return new Chip { Category = ChipCategory.Socket, Display = $"{socket.SocketNumber} sockets",
                Attribute = "Sockets", Operator = ">=", Value = socket.SocketNumber.ToString(),
                DedupKey = "Socket:n" + socket.SocketNumber };

        List<Chip> mods;
        try { mods = ModChips(item).ToList(); } catch { mods = []; }
        foreach (var chip in mods)
            yield return chip;
    }

    // Reads one live ItemData property in isolation. A transient memory-read failure (component
    // not yet streamed, or IFL throwing on a malformed item) yields the fallback instead of
    // throwing, so one unreadable section never discards the rest of the item's chips.
    private static T TryRead<T>(Func<T> read, T fallback = default)
    {
        try { return read(); }
        catch { return fallback; }
    }

    private static IEnumerable<(string key, string display)> BoolFlags(ItemData item)
    {
        if (item.IsCorrupted)  yield return ("IsCorrupted", "Corrupted");
        if (item.IsIdentified) yield return ("IsIdentified", "Identified");
        if (item.IsWeapon)     yield return ("IsWeapon", "Weapon");
        if (item.Enchanted)    yield return ("Enchanted", "Enchanted");
    }

    private static IEnumerable<Chip> ModChips(ItemData item)
    {
        // Resolve the item's mods to ItemMod via FindMods over the known mod names.
        var seen = new HashSet<string>();
        var names = item.ModsNames ?? new List<string>();
        foreach (var name in names)
        {
            List<ItemMod> mods;
            try { mods = item.FindMods(name); } catch { continue; }
            if (mods == null) continue;

            foreach (var mod in mods)
            {
                var token = !string.IsNullOrEmpty(mod.Group) ? mod.Group : mod.RawName ?? mod.Name;
                if (string.IsNullOrEmpty(token)) continue;
                // Skip placeholder/display-only stats (e.g. "DummyStatDisplayNothing").
                if (token.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!seen.Add("Mod:" + token)) continue;

                var display = !string.IsNullOrEmpty(mod.Translation) ? mod.Translation
                            : !string.IsNullOrEmpty(mod.DisplayName) ? mod.DisplayName : token;

                int? min = null, max = null;
                if (mod.ValuesMinMax is { Length: > 0 })
                {
                    min = mod.ValuesMinMax[0].Min;
                    max = mod.ValuesMinMax[0].Max;
                }
                var rolled = mod.Values is { Count: > 0 } ? mod.Values[0] : 0;

                yield return new Chip
                {
                    Category = ChipCategory.Mod,
                    Display = display,
                    DedupKey = "Mod:" + token,
                    Mod = new ModRef
                    {
                        Display = display,
                        MatchToken = token,
                        Mode = "Value",
                        ValueIndex = 0,
                        Threshold = rolled,
                        Min = min,
                        Max = max,
                        GameStats = ResolveGameStats(mod),
                    }
                };
            }
        }
    }

    // Best-effort: resolve a mod's GameStat names for stat-mode. Ships returning []
    // (stat-mode disabled per mod) until the exact ModRecord stat accessor is confirmed
    // in-game; this is the spec's graceful-degradation path (§9).
    private static string[] ResolveGameStats(ItemMod mod)
    {
        return System.Array.Empty<string>();
    }

    // ---- Rich stat chips (tooltip "augmented" header block) ---------------------------------

    // Whether a stat's ItemStats DSL compiles on the live IFL, cached. Guards against GameStat
    // values that have no enum name (ToString() yields a number), which wouldn't compile.
    private static readonly Dictionary<string, bool> _statCompileCache = new();

    // Clean labels for the map reward stats, matching the in-game tooltip's augmented header. Any
    // other "...FinalFromMap" stat (future additions) falls back to a cleaned-up name.
    private static readonly Dictionary<string, string> MapRewardLabels = new(StringComparer.Ordinal)
    {
        ["MapItemDropRarityPctFinalFromMap"] = "Item Rarity",
        ["MapItemDropQuantityPctFinalFromMap"] = "Item Quantity",
        ["MapPackSizePctFinalFromMap"] = "Pack Size",
        ["MapMapItemDropChancePctFinalFromMap"] = "Waystone Drop Chance",
        ["MapNumberOfMagicAndRarePacksPctFinalAndRareMonsterModifiersChancePctFinalFromMap"] = "Monster Rarity",
    };

    // The header data the tooltip shows above the mod list: scalars (Item Level, Quality, Map Tier)
    // plus the map reward block (Item Rarity, Pack Size, Monster Rarity, Waystone Drop Chance). Each
    // emits a chip that adds a ">= current value" condition.
    internal static IEnumerable<Chip> StatChips(ItemData item)
    {
        var ilvl = TryRead(() => item.ItemLevel, 0);
        if (ilvl > 0 && AttributeCatalog.Find("ItemLevel") != null)
            yield return ScalarChip("ItemLevel", "Item Level", ilvl);

        var quality = TryRead(() => item.ItemQuality, 0);
        if (quality > 0 && AttributeCatalog.Find("ItemQuality") != null)
            yield return ScalarChip("ItemQuality", "Quality", quality);

        // MapInfo.Tier is the one MapInfo field IFL actually fills. Rarity/Quantity/PackSize read 0
        // (IFL reads the non-"FinalFromMap" stat keys, which waystones don't carry), so the real
        // reward values come through the aggregated ItemStats below instead.
        var map = TryRead(() => item.MapInfo);
        if (map != null && TryRead(() => map.IsMap, false) && map.Tier > 0 &&
            AttributeCatalog.Find("MapTier") != null)
            yield return ScalarChip("MapTier", "Map Tier", map.Tier);

        var arm = TryRead(() => item.ArmourInfo);
        if (arm != null)
        {
            if (arm.Armour > 0 && AttributeCatalog.Find("Armour") != null)
                yield return ScalarChip("Armour", "Base Armour", arm.Armour);
            if (arm.Evasion > 0 && AttributeCatalog.Find("Evasion") != null)
                yield return ScalarChip("Evasion", "Base Evasion", arm.Evasion);
            if (arm.ES > 0 && AttributeCatalog.Find("EnergyShield") != null)
                yield return ScalarChip("EnergyShield", "Base Energy Shield", arm.ES);
        }

        IReadOnlyDictionary<GameStat, int> agg = null;
        try { agg = item.ItemStats; } catch { agg = null; }
        if (agg == null) yield break;

        foreach (var kv in agg)
        {
            var name = kv.Key.ToString();
            if (name.IndexOf("FinalFromMap", StringComparison.Ordinal) < 0) continue; // reward block only
            if (!StatCompiles(name)) continue;                                         // unnamed GameStat guard

            var label = MapRewardLabels.TryGetValue(name, out var l) ? l : CleanHumanize(name);

            yield return new Chip
            {
                Category = ChipCategory.Stat,
                Display = label,
                DedupKey = "Stat:" + name,
                Mod = new ModRef
                {
                    Display = label,
                    MatchByStat = true,
                    GameStats = [name],
                    Mode = "Value",
                    Threshold = kv.Value,
                }
            };
        }
    }

    // Scalar attribute chip (Item Level, Quality, Map Tier). Display is the bare label; the card
    // appends ">= value" from Operator/Value. Compiles via AttributeCatalog (caller checks the key).
    private static Chip ScalarChip(string attrKey, string display, int value) => new()
    {
        Category = ChipCategory.Stat,
        Display = display,
        Attribute = attrKey,
        Operator = ">=",
        Value = value.ToString(),
        DedupKey = "Stat:" + attrKey,
    };

    // Fallback label for a "...FinalFromMap" reward stat not in MapRewardLabels: drop the noisy
    // suffixes/prefix, then split, e.g. "MapItemDropRarityPctFinalFromMap" -> "Item Drop Rarity".
    private static string CleanHumanize(string enumName)
    {
        var s = (enumName ?? "").Replace("FinalFromMap", "").Replace("Pct", "");
        if (s.StartsWith("Map", StringComparison.Ordinal)) s = s.Substring(3);
        return Humanize(s);
    }

    // Splits a PascalCase identifier into words, e.g. "ItemDropRarity" -> "Item Drop Rarity".
    private static string Humanize(string enumName)
    {
        if (string.IsNullOrEmpty(enumName)) return enumName;
        var sb = new System.Text.StringBuilder(enumName.Length + 8);
        for (var i = 0; i < enumName.Length; i++)
        {
            var c = enumName[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(enumName[i - 1])) sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString();
    }

    // True if `ItemStats[GameStat.X] >= 0` compiles on the live IFL — i.e. X is a named GameStat
    // member. IFL uses Dynamic LINQ, so the indexer (not the GetValueOrDefault extension) is the
    // form that resolves. Cached per stat name.
    private static bool StatCompiles(string statName)
    {
        if (_statCompileCache.TryGetValue(statName, out var ok)) return ok;
        ok = QueryCompiler.Validate($"ItemStats[GameStat.{statName}] >= 0").ok;
        _statCompileCache[statName] = ok;
        return ok;
    }
}

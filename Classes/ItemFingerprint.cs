using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;

namespace Stashie.Classes;

/// <summary>
/// Builds a stable identity string ("fingerprint") for an inventory item, used by the
/// dynamic-ignore feature to recognise the same item regardless of which cell it occupies.
/// Pure and stateless: same item state always yields the same string.
/// </summary>
public static class ItemFingerprint
{
    /// <summary>
    /// Returns a stable fingerprint for the given item entity, or null if the entity is null.
    /// Falls back to the entity path when the item has no Mods component.
    /// The fingerprint combines base path + rarity + unique name + every implicit/explicit/
    /// corruption/enchant mod's RawName and roll Values (exact-item matching).
    /// </summary>
    public static string Build(Entity itemEntity)
    {
        if (itemEntity == null)
            return null;

        var mods = itemEntity.GetComponent<Mods>();
        if (mods == null)
            return itemEntity.Path;

        var tokens = new List<string>
        {
            $"B:{itemEntity.Path}",
            $"R:{mods.ItemRarity}",
            $"U:{mods.UniqueName}"
        };

        AppendMods(tokens, "I", mods.ImplicitMods);
        AppendMods(tokens, "E", mods.ExplicitMods);
        AppendMods(tokens, "C", mods.CorruptionImplicitMods);
        AppendMods(tokens, "N", mods.EnchantedMods);

        return string.Join("|", tokens);
    }

    private static void AppendMods(List<string> tokens, string prefix, List<ItemMod> mods)
    {
        if (mods == null || mods.Count == 0)
            return;

        // Sort within each category so the framework's memory ordering can't change the result.
        var modTokens = mods
            .Select(m => $"{prefix}:{m.RawName}:{string.Join(",", m.Values ?? new List<int>())}")
            .OrderBy(s => s, StringComparer.Ordinal);

        tokens.AddRange(modTokens);
    }
}

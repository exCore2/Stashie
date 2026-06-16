using System.Collections.Generic;

namespace Stashie.Classes;

public enum AttrKind { String, Number, Bool, Enum }

public class AttrDef
{
    public string Key;          // user-facing + ConditionNode.Attribute
    public string Dsl;          // DSL property, e.g. "ClassName"
    public AttrKind Kind;
    public string EnumType;     // for Enum kind, e.g. "ItemRarity"
    public string[] EnumValues; // for Enum kind, e.g. ["Normal","Magic","Rare","Unique"]
    public string[] Operators;  // operators offered in the UI
}

public static class AttributeCatalog
{
    // Operators are also what QueryCompiler understands. Map flags use has/notHas.
    public static readonly List<AttrDef> All =
    [
        new() { Key = "ClassName",  Dsl = "ClassName",  Kind = AttrKind.String, Operators = ["==","!=","contains"] },
        new() { Key = "BaseName",   Dsl = "BaseName",   Kind = AttrKind.String, Operators = ["==","!=","contains"] },
        new() { Key = "Path",       Dsl = "Path",       Kind = AttrKind.String, Operators = ["contains"] },
        new() { Key = "Rarity",     Dsl = "Rarity",     Kind = AttrKind.Enum,   EnumType = "ItemRarity",
                EnumValues = ["Normal","Magic","Rare","Unique"], Operators = ["==","!="] },
        new() { Key = "ItemLevel",  Dsl = "ItemLevel",  Kind = AttrKind.Number, Operators = ["==","!=",">=","<=",">","<"] },
        new() { Key = "ItemQuality",Dsl = "ItemQuality",Kind = AttrKind.Number, Operators = ["==",">=","<="] },
        new() { Key = "Armour",       Dsl = "ArmourInfo.Armour",  Kind = AttrKind.Number, Operators = ["==",">=","<="] },
        new() { Key = "Evasion",      Dsl = "ArmourInfo.Evasion", Kind = AttrKind.Number, Operators = ["==",">=","<="] },
        new() { Key = "EnergyShield", Dsl = "ArmourInfo.ES",      Kind = AttrKind.Number, Operators = ["==",">=","<="] },
        new() { Key = "MapTier",     Dsl = "MapInfo.Tier",     Kind = AttrKind.Number, Operators = ["==",">=","<="] },
        new() { Key = "Sockets",    Dsl = "SocketInfo.SocketNumber",    Kind = AttrKind.Number, Operators = ["==",">="] },
        new() { Key = "Links",      Dsl = "SocketInfo.LargestLinkSize", Kind = AttrKind.Number, Operators = ["==",">="] },
        new() { Key = "StackSize",  Dsl = "StackInfo.Count", Kind = AttrKind.Number, Operators = ["==",">=","<="] },

        new() { Key = "IsCorrupted",   Dsl = "IsCorrupted",   Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "IsIdentified",  Dsl = "IsIdentified",  Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "IsMap",         Dsl = "IsMap",         Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "IsWeapon",      Dsl = "IsWeapon",      Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "Enchanted",     Dsl = "Enchanted",     Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "IsBlightMap",   Dsl = "IsBlightMap",   Kind = AttrKind.Bool, Operators = ["has","notHas"] },
        new() { Key = "IsElderGuardianMap", Dsl = "IsElderGuardianMap", Kind = AttrKind.Bool, Operators = ["has","notHas"] },
    ];

    public static AttrDef Find(string key)
    {
        foreach (var d in All)
            if (d.Key == key) return d;
        return null;
    }

    public static AttrDef FindByDsl(string dsl)
    {
        foreach (var d in All)
            if (d.Dsl == dsl) return d;
        return null;
    }

    // Drops entries whose DSL doesn't compile against the live ItemFilterLibrary build,
    // so guessed accessors (MapTier, IsMap, ...) never ship broken. Call once at load.
    public static void ProbeAndPrune(System.Action<string> logDropped = null)
    {
        var kept = new List<AttrDef>();
        foreach (var d in All)
        {
            var probe = d.Kind switch
            {
                AttrKind.Number => $"{d.Dsl} >= 0",
                AttrKind.Bool   => d.Dsl,
                AttrKind.Enum   => $"{d.Dsl} == {d.EnumType}.{d.EnumValues[0]}",
                _               => $"{d.Dsl} == \"x\"",
            };

            if (Compartments.QueryCompiler.Validate(probe).ok)
                kept.Add(d);
            else
                logDropped?.Invoke(d.Key);
        }

        All.Clear();
        All.AddRange(kept);
    }
}

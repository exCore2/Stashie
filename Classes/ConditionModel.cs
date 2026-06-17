using System.Collections.Generic;

namespace Stashie.Classes;

// Tagged-union node so Newtonsoft (de)serializes without a polymorphic converter.
// Kind == "And"/"Or"  -> group, uses Children.
// Kind == "Leaf"      -> single condition: a Mod (if Mod != null) or an Attribute.
public class ConditionNode
{
    public string Kind = "And";                 // "And" | "Or" | "Leaf"
    public List<ConditionNode> Children = [];    // groups only

    // Leaf (attribute) fields:
    public string Attribute;                     // AttributeCatalog key, e.g. "ClassName"
    public string Operator;                      // "==","!=",">=","<=",">","<","contains","has","notHas"
    public string Value;                         // raw operand, compiler types/escapes it
    public string Raw;                           // when non-null on a Leaf: verbatim DSL fragment (round-trip fallback)

    public ModRef Mod;                           // leaf is a mod condition when non-null
}

public class ModRef
{
    public string Display;       // human chip text, e.g. "+ to Spirit"
    public string MatchToken;    // FindMods(...) token (group or validated stem)
    public string[] GameStats = [];   // resolved GameStat names for stat-mode
    public bool MatchByStat;     // per-condition toggle
    public string Mode = "Value";// "Has" | "Value"
    public int ValueIndex;       // which Values[] index
    public int Threshold;        // value for "Value" mode
    public int? Min, Max;        // affix range for the slider
}

using System.Drawing;
using ExileCore2.Shared.Helpers;     // ToImguiVec4
using ImGuiNET;
using Stashie.Classes;               // AttrKind
using Stashie.Compartments;          // ChipCategory
using Vector4N = System.Numerics.Vector4;

namespace Stashie.Ui;

public static class Controls
{
    public static readonly Vector4N Accent = new(0.88f, 0.56f, 0.24f, 1f);  // active-group border
    public static readonly Vector4N Warn   = new(0.95f, 0.60f, 0.25f, 1f);  // raw-leaf tint
    public static readonly Vector4N Muted  = new(0.55f, 0.53f, 0.48f, 1f);

    // null = neutral, true = ok/green, false = error/red.
    public static void StatusDot(bool? ok)
    {
        var col = ok switch { true => Color.LimeGreen, false => Color.IndianRed, _ => Color.Gray };
        var s   = ok switch { true => "(*)", false => "(x)", _ => "( )" };
        ImGui.TextColored(col.ToImguiVec4(), s);
    }

    public static Vector4N CategoryColor(ChipCategory c) => (c switch
    {
        ChipCategory.Class  => Color.SkyBlue,
        ChipCategory.Base   => Color.Goldenrod,
        ChipCategory.Flag   => Color.MediumAquamarine,
        ChipCategory.Socket => Color.MediumPurple,
        ChipCategory.Mod    => Color.YellowGreen,
        _ => Color.Gainsboro,
    }).ToImguiVec4();

    public static Vector4N AttrColor(AttrKind k) => (k switch
    {
        AttrKind.String => Color.Goldenrod,
        AttrKind.Number => Color.SkyBlue,
        AttrKind.Enum   => Color.MediumPurple,
        AttrKind.Bool   => Color.LightSalmon,
        _ => Color.Gainsboro,
    }).ToImguiVec4();
}

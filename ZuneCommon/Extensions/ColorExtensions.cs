using System.Numerics;

namespace ZuneCommon;

// internal: plugins have their own copy of this helper; a public one would make calls ambiguous
internal static class ColorExtensions {
    /// <summary>Packs a 0..1 RGBA color into the ABGR uint ImGui draw lists expect.</summary>
    public static uint ToUintColor(this Vector4 color) {
        var r = (uint)(color.X * 255.0f);
        var g = (uint)(color.Y * 255.0f);
        var b = (uint)(color.Z * 255.0f);
        var a = (uint)(color.W * 255.0f);

        return (a << 24) | (b << 16) | (g << 8) | r;
    }
}

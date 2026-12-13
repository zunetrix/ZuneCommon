using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>What the scene hands every effect each frame. Positions are local to the area (0..Size).</summary>
public readonly record struct FxContext(Vector2 Size, float Intensity, float Scale);

public interface IParticleEffect {
    string Name { get; }
    bool Enabled { get; set; }
    int Count { get; }

    void Update(float dt, in FxContext ctx);

    /// <summary>Shapes (circles, quads, lines) drawn with the current font's texture.</summary>
    void DrawShapes(ImDrawListPtr dl, Vector2 origin);

    /// <summary>FontAwesome glyphs, drawn after every shape while the icon font is pushed.</summary>
    void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont);

    /// <summary>Fires the effect's highlight now (a rocket, a confetti burst, a lightning strike...). Debug aid.</summary>
    void Burst();

    void Clear();
}

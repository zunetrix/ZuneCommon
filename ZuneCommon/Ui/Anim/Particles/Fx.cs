using System;
using System.Numerics;

namespace ZuneCommon.Ui.Anim;

/// <summary>Small math and color helpers shared by the effects. Colors are ImGui ABGR (0xAABBGGRR).</summary>
public static class Fx {
    public static float Range(float min, float max) => min + Random.Shared.NextSingle() * (max - min);

    public static float Rand01() => Random.Shared.NextSingle();

    public static bool Chance(float p) => Random.Shared.NextSingle() < p;

    public static T Pick<T>(T[] items) => items[Random.Shared.Next(items.Length)];

    /// <summary>Color from 0xRRGGBB, alpha left at 0 (set it with <see cref="WithAlpha"/>).</summary>
    public static uint Hex(uint rrggbb) =>
        ((rrggbb & 0xFF) << 16) | (rrggbb & 0xFF00) | ((rrggbb >> 16) & 0xFF);

    public static uint WithAlpha(uint color, float alpha) {
        var a = (uint)Math.Clamp((int)(alpha * 255f + 0.5f), 0, 255);
        return (color & 0x00FFFFFF) | (a << 24);
    }

    public static uint Lerp(uint a, uint b, float t) {
        t = Math.Clamp(t, 0f, 1f);
        uint Channel(int shift) {
            var ca = (a >> shift) & 0xFF;
            var cb = (b >> shift) & 0xFF;
            return (uint)(ca + (cb - (float)ca) * t) << shift;
        }
        return Channel(0) | Channel(8) | Channel(16) | Channel(24);
    }

    /// <summary>1 in the middle of the life, ramping from 0 over <paramref name="fadeIn"/> and back to 0 over <paramref name="fadeOut"/> seconds.</summary>
    public static float FadeInOut(float age, float life, float fadeIn, float fadeOut) {
        var a = fadeIn > 0f ? Math.Min(1f, age / fadeIn) : 1f;
        var b = fadeOut > 0f ? Math.Min(1f, (life - age) / fadeOut) : 1f;
        return Math.Clamp(Math.Min(a, b), 0f, 1f);
    }

    public static Vector2 Rotate(Vector2 v, float sin, float cos) => new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
}

using System;
using System.Numerics;

using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>The built-in seasonal themes and their default periods.</summary>
public static class AnimationThemes {
    public static readonly AnimationTheme Christmas = new(
        "christmas", "Christmas", FontAwesomeIcon.Snowflake,
        new FixedPeriod(1, 12, 26, 12), 1,
        static () => [
            new BackdropEffect(Fx.Hex(0x0B1E3A), Fx.Hex(0x3A6EA5)) { Alpha = 0.22f },
            new StarfieldEffect(Fx.Hex(0xFFFFFF), 35) { Band = 0.4f, Alpha = 0.6f },
            new FloatingGlyphEffect("Sleigh",
                [FontAwesomeIcon.Sleigh],
                [Fx.Hex(0xE63946)], 1) {
                Motion = GlyphMotion.Cross, SpawnRate = 0.06f, SpeedMin = 90f, SpeedMax = 120f,
                SizeMin = 18f, SizeMax = 20f, SwayAmp = 8f, SwayFreq = 2f, Tilt = 0.08f,
                CrossBand = 0.25f, ArtFacesLeft = false, Prefill = 0f, Glow = 0.25f,
            },
            new FloatingGlyphEffect("Gifts",
                [FontAwesomeIcon.Gift, FontAwesomeIcon.Gifts, FontAwesomeIcon.CandyCane, FontAwesomeIcon.Bell,
                 FontAwesomeIcon.HollyBerry, FontAwesomeIcon.Mitten, FontAwesomeIcon.Star],
                [Fx.Hex(0xE63946), Fx.Hex(0x2A9D8F), Fx.Hex(0xFFD166), Fx.Hex(0xF1FAEE)], 10) {
                Motion = GlyphMotion.Fall, SpawnRate = 0.5f, SpeedMin = 25f, SpeedMax = 45f,
                SizeMin = 12f, SizeMax = 18f, SpinMax = 0.8f, SwayAmp = 14f, Alpha = 0.85f, Prefill = 0.2f,
            },
            new SnowEffect(),
            new SnowGroundEffect(Fx.Hex(0xF4F8FF)),
            new DecorGlyphEffect("Snowmen & trees",
                new DecorGlyph(FontAwesomeIcon.Tree, new Vector2(0.07f, 1f), 34f, Fx.Hex(0x1B4332), 1f),
                new DecorGlyph(FontAwesomeIcon.Gift, new Vector2(0.035f, 1f), 14f, Fx.Hex(0xE63946), 1.6f),
                new DecorGlyph(FontAwesomeIcon.Gift, new Vector2(0.105f, 1f), 12f, Fx.Hex(0xFFD166), 1.8f),
                new DecorGlyph(FontAwesomeIcon.Snowman, new Vector2(0.15f, 1f), 26f, Fx.Hex(0xFFFFFF), 2f),
                new DecorGlyph(FontAwesomeIcon.Tree, new Vector2(0.9f, 1f), 28f, Fx.Hex(0x2D6A4F), 1.5f),
                new DecorGlyph(FontAwesomeIcon.Gifts, new Vector2(0.945f, 1f), 14f, Fx.Hex(0x2A9D8F), 2.2f),
                new DecorGlyph(FontAwesomeIcon.Snowman, new Vector2(0.82f, 1f), 20f, Fx.Hex(0xF1FAEE), 3f)) {
                Sway = 0.05f,
            },
            new TitleEffect("Merry Christmas!", [Fx.Hex(0xE63946), Fx.Hex(0xF1FAEE), Fx.Hex(0x2A9D8F)], TitleStyle.Wave),
        ]);

    public static readonly AnimationTheme NewYear = new(
        "newyear", "New Year", FontAwesomeIcon.GlassCheers,
        new FixedPeriod(31, 12, 2, 1), 2,
        static () => {
            uint[] gold = [Fx.Hex(0xFFD166), Fx.Hex(0xF4A261), Fx.Hex(0xE9C46A), Fx.Hex(0xFFFFFF), Fx.Hex(0xC0C0C0)];
            return [
                new BackdropEffect(Fx.Hex(0x05081A), Fx.Hex(0x1D2B53)) { Alpha = 0.35f, Breath = 0.1f },
                new StarfieldEffect(Fx.Hex(0xFFF3C4), 50),
                new FireworkEffect([Fx.Hex(0xFF4D6D), Fx.Hex(0xFFD166), Fx.Hex(0x4CC9F0), Fx.Hex(0x80FFDB), Fx.Hex(0xC77DFF), Fx.Hex(0xFFFFFF)]),
                new ConfettiEffect(gold, 90) { SpawnRate = 10f, Gravity = 50f },
                new FloatingGlyphEffect("Sparkles",
                    [FontAwesomeIcon.Star, FontAwesomeIcon.Burst],
                    [Fx.Hex(0xFFD166), Fx.Hex(0xFFF3C4)], 12) {
                    Motion = GlyphMotion.Fall, SpawnRate = 1.2f, SpeedMin = 12f, SpeedMax = 25f,
                    SizeMin = 6f, SizeMax = 10f, SwayAmp = 10f, Flicker = 0.8f, SpinMax = 1.2f, Alpha = 0.9f,
                },
                new DecorGlyphEffect("Toast",
                    new DecorGlyph(FontAwesomeIcon.GlassCheers, new Vector2(0.1f, 1f), 30f, Fx.Hex(0xFFD166), 0.5f),
                    new DecorGlyph(FontAwesomeIcon.Cocktail, new Vector2(0.9f, 1f), 26f, Fx.Hex(0xE9C46A), 1f)) {
                    Sway = 0.08f, SwaySpeed = 1.6f, Glow = 0.25f,
                },
                new TitleEffect("Happy New Year!", [Fx.Hex(0xB8860B), Fx.Hex(0xFFD166), Fx.Hex(0xE9C46A)], TitleStyle.Shimmer),
            ];
        });

    public static readonly AnimationTheme Valentines = new(
        "valentines", "Valentine's Day", FontAwesomeIcon.Heart,
        new FixedPeriod(10, 2, 15, 2), 1,
        static () => [
            new BackdropEffect(Fx.Hex(0xFF8FAB), Fx.Hex(0x9D0208)) { Alpha = 0.16f, Breath = 0.35f, BreathSpeed = 1.1f },
            new FloatingGlyphEffect("Hearts",
                [FontAwesomeIcon.Heart, FontAwesomeIcon.Heart, FontAwesomeIcon.Heart, FontAwesomeIcon.KissWinkHeart, FontAwesomeIcon.GrinHearts],
                [Fx.Hex(0xFF4D6D), Fx.Hex(0xFF758F), Fx.Hex(0xFF8FA3), Fx.Hex(0xC9184A), Fx.Hex(0xFFB3C1)], 36) {
                Motion = GlyphMotion.Rise, SpawnRate = 3.5f, SpeedMin = 35f, SpeedMax = 70f,
                SizeMin = 10f, SizeMax = 24f, SwayAmp = 16f, SwayFreq = 1.4f, Tilt = 0.25f,
                Pulse = 0.18f, PulseSpeed = 6f, Glow = 0.35f, Prefill = 0.4f,
            },
            new FloatingGlyphEffect("Love letters",
                [FontAwesomeIcon.Envelope, FontAwesomeIcon.Dove],
                [Fx.Hex(0xFFF0F3), Fx.Hex(0xFFCCD5)], 2) {
                Motion = GlyphMotion.Cross, SpawnRate = 0.15f, SpeedMin = 40f, SpeedMax = 60f,
                SizeMin = 16f, SizeMax = 20f, SwayAmp = 14f, SwayFreq = 1.5f, Tilt = 0.2f,
                CrossBand = 0.5f, ArtFacesLeft = false, Prefill = 0f,
            },
            new FloatingGlyphEffect("Sparkles",
                [FontAwesomeIcon.Star],
                [Fx.Hex(0xFFFFFF), Fx.Hex(0xFFE5EC)], 14) {
                Motion = GlyphMotion.Rise, SpawnRate = 2f, SpeedMin = 15f, SpeedMax = 30f,
                SizeMin = 5f, SizeMax = 8f, SwayAmp = 8f, Flicker = 0.8f, SpinMax = 1.5f, Alpha = 0.8f,
            },
            new FireworkEffect([Fx.Hex(0xFF4D6D), Fx.Hex(0xFFB3C1), Fx.Hex(0xFFFFFF)], 160) {
                Shapes = [FireworkShape.Heart], LaunchRate = 0.18f, SparksPerBurst = 60,
            },
            new TitleEffect("Happy Valentine's!", [Fx.Hex(0xFF4D6D), Fx.Hex(0xFFB3C1), Fx.Hex(0xC9184A)], TitleStyle.Wave),
        ]);

    public static readonly AnimationTheme Halloween = new(
        "halloween", "Halloween", FontAwesomeIcon.Ghost,
        new FixedPeriod(25, 10, 1, 11), 1,
        static () => [
            new BackdropEffect(Fx.Hex(0x240046), Fx.Hex(0xFF6D00)) {
                Alpha = 0.16f, Vignette = Fx.Hex(0x10002B), VignetteAlpha = 0.55f, Breath = 0.3f, BreathSpeed = 0.8f,
            },
            new DecorGlyphEffect("Moon & cat",
                new DecorGlyph(FontAwesomeIcon.Moon, new Vector2(0.86f, 0.16f), 40f, Fx.Hex(0xFFE8A3)),
                new DecorGlyph(FontAwesomeIcon.Cat, new Vector2(0.1f, 1f), 26f, Fx.Hex(0x0B0B0F), 1.5f),
                new DecorGlyph(FontAwesomeIcon.SkullCrossbones, new Vector2(0.92f, 1f), 18f, Fx.Hex(0xE9ECEF), 3f)) {
                Glow = 0.35f, Sway = 0.03f,
            },
            new FogEffect(Fx.Hex(0xC8B6FF)),
            new FloatingGlyphEffect("Ghosts",
                [FontAwesomeIcon.Ghost],
                [Fx.Hex(0xF8F9FA), Fx.Hex(0xE0E1FF)], 8) {
                Motion = GlyphMotion.Rise, SpawnRate = 0.45f, SpeedMin = 18f, SpeedMax = 32f,
                SizeMin = 16f, SizeMax = 28f, SwayAmp = 26f, SwayFreq = 0.9f, Tilt = 0.18f,
                Flicker = 0.6f, Glow = 0.3f, Alpha = 0.8f,
            },
            new FloatingGlyphEffect("Crows",
                [FontAwesomeIcon.Crow],
                [Fx.Hex(0x1B1B1E), Fx.Hex(0x2B2D42)], 4) {
                Motion = GlyphMotion.Cross, SpawnRate = 0.2f, SpeedMin = 70f, SpeedMax = 120f,
                SizeMin = 14f, SizeMax = 20f, SwayAmp = 10f, SwayFreq = 3f, Alpha = 0.95f,
                CrossBand = 0.45f, ArtFacesLeft = true, Prefill = 0f,
            },
            new FloatingGlyphEffect("Witch",
                [FontAwesomeIcon.Broom, FontAwesomeIcon.HatWizard],
                [Fx.Hex(0x7B2CBF), Fx.Hex(0x3C096C)], 1) {
                Motion = GlyphMotion.Cross, SpawnRate = 0.05f, SpeedMin = 110f, SpeedMax = 140f,
                SizeMin = 18f, SizeMax = 22f, SwayAmp = 18f, SwayFreq = 1.8f, Tilt = 0.15f,
                CrossBand = 0.3f, ArtFacesLeft = false, Prefill = 0f, Glow = 0.2f,
            },
            new SpiderEffect(Fx.Hex(0x111111)),
            new LightningEffect(Fx.Hex(0xD0BFFF)),
            new TitleEffect("Happy Halloween!", [Fx.Hex(0xFF6D00), Fx.Hex(0xFF9E00), Fx.Hex(0x9D4EDD)], TitleStyle.Flicker),
        ]);

    public static readonly AnimationTheme AprilFools = new(
        "aprilfools", "April Fools", FontAwesomeIcon.Laugh,
        new FixedPeriod(1, 4, 1, 4), 1,
        static () => [
            new BackdropEffect(Fx.Hex(0x4CC9F0), Fx.Hex(0x80FFDB)) { Alpha = 0.12f },
            new FloatingGlyphEffect("Fish",
                [FontAwesomeIcon.Fish],
                [Fx.Hex(0xFF9F1C), Fx.Hex(0x4CC9F0), Fx.Hex(0xF15BB5), Fx.Hex(0x80FFDB)], 10) {
                Motion = GlyphMotion.Cross, SpawnRate = 0.9f, SpeedMin = 40f, SpeedMax = 90f,
                SizeMin = 14f, SizeMax = 22f, SwayAmp = 12f, SwayFreq = 2.5f, Tilt = 0.2f,
                CrossBand = 0.95f, ArtFacesLeft = false,
            },
            new FloatingGlyphEffect("Faces",
                [FontAwesomeIcon.GrinSquintTears, FontAwesomeIcon.GrinTongueWink, FontAwesomeIcon.LaughSquint, FontAwesomeIcon.Poo],
                [Fx.Hex(0xFFD60A), Fx.Hex(0xFFC300)], 8) {
                Motion = GlyphMotion.Rise, SpawnRate = 0.7f, SpeedMin = 30f, SpeedMax = 55f,
                SizeMin = 14f, SizeMax = 22f, SwayAmp = 20f, SwayFreq = 2f, SpinMax = 2.5f, Pulse = 0.2f, PulseSpeed = 4f,
            },
            new ConfettiEffect([Fx.Hex(0xFF006E), Fx.Hex(0xFB5607), Fx.Hex(0xFFBE0B), Fx.Hex(0x3A86FF), Fx.Hex(0x8338EC)], 110) {
                Gravity = -45f, SpawnRate = 14f,
            },
            new TitleEffect("April Fools!", [Fx.Hex(0xFF006E), Fx.Hex(0xFFBE0B), Fx.Hex(0x3A86FF), Fx.Hex(0x8338EC)], TitleStyle.Prank),
        ]);

    public static readonly AnimationTheme StPatricks = new(
        "stpatricks", "St. Patrick's Day", FontAwesomeIcon.Clover,
        new FixedPeriod(15, 3, 17, 3), 1,
        static () => [
            new BackdropEffect(Fx.Hex(0x0B3D2E), Fx.Hex(0x40916C)) { Alpha = 0.18f },
            // Feet on the bottom edge: the left one ends at the pot of gold.
            new RainbowEffect(RainbowEffect.PrideColors) { Center = new Vector2(0.78f, 1f), Radius = 0.3f, BandWidth = 5f, Alpha = 0.3f },
            new FloatingGlyphEffect("Clovers",
                [FontAwesomeIcon.Clover],
                [Fx.Hex(0x2D6A4F), Fx.Hex(0x40916C), Fx.Hex(0x52B788), Fx.Hex(0x95D5B2)], 26) {
                Motion = GlyphMotion.Fall, SpawnRate = 2.5f, SpeedMin = 25f, SpeedMax = 50f,
                SizeMin = 9f, SizeMax = 20f, SwayAmp = 18f, SpinMax = 1.4f, Alpha = 0.85f, Prefill = 0.4f,
            },
            new FloatingGlyphEffect("Coins",
                [FontAwesomeIcon.Coins],
                [Fx.Hex(0xFFD166), Fx.Hex(0xE9C46A)], 10) {
                Motion = GlyphMotion.Fall, SpawnRate = 0.8f, SpeedMin = 40f, SpeedMax = 70f,
                SizeMin = 10f, SizeMax = 14f, SwayAmp = 6f, Flicker = 0.4f, Glow = 0.25f, Alpha = 0.95f,
            },
            new DecorGlyphEffect("Pub",
                new DecorGlyph(FontAwesomeIcon.Beer, new Vector2(0.08f, 1f), 26f, Fx.Hex(0xF4A261), 0.5f),
                new DecorGlyph(FontAwesomeIcon.SackDollar, new Vector2(0.5f, 1f), 26f, Fx.Hex(0xFFD166), 2.5f),
                new DecorGlyph(FontAwesomeIcon.Coins, new Vector2(0.56f, 1f), 16f, Fx.Hex(0xE9C46A), 3f)) {
                Sway = 0.06f, SwaySpeed = 1.4f, Glow = 0.2f,
            },
            new TitleEffect("Happy St. Patrick's Day!", [Fx.Hex(0x2D6A4F), Fx.Hex(0x52B788), Fx.Hex(0xFFD166)], TitleStyle.Shimmer),
        ]);

    public static readonly AnimationTheme Easter = new(
        "easter", "Easter", FontAwesomeIcon.Egg,
        new EasterPeriod(3, 1), 1,
        static () => {
            uint[] pastel = [Fx.Hex(0xFFADAD), Fx.Hex(0xFFD6A5), Fx.Hex(0xFDFFB6), Fx.Hex(0xCAFFBF), Fx.Hex(0x9BF6FF), Fx.Hex(0xBDB2FF), Fx.Hex(0xFFC6FF)];
            return [
                new BackdropEffect(Fx.Hex(0xBDE0FE), Fx.Hex(0xCAFFBF)) { Alpha = 0.14f },
                new DecorGlyphEffect("Sun",
                    new DecorGlyph(FontAwesomeIcon.Sun, new Vector2(0.1f, 0.16f), 36f, Fx.Hex(0xFFD166))) {
                    Glow = 0.4f, Sway = 0.15f, SwaySpeed = 0.5f,
                },
                new ConfettiEffect(pastel, 60) { SpawnRate = 6f, Gravity = 35f, Alpha = 0.8f },
                new FloatingGlyphEffect("Doves",
                    [FontAwesomeIcon.Dove],
                    [Fx.Hex(0xFFFFFF)], 2) {
                    Motion = GlyphMotion.Cross, SpawnRate = 0.12f, SpeedMin = 60f, SpeedMax = 80f,
                    SizeMin = 16f, SizeMax = 20f, SwayAmp = 12f, SwayFreq = 2.5f,
                    CrossBand = 0.4f, ArtFacesLeft = false, Prefill = 0f,
                },
                new DecorGlyphEffect("Eggs",
                    new DecorGlyph(FontAwesomeIcon.Seedling, new Vector2(0.06f, 1f), 22f, Fx.Hex(0x52B788), 0.5f),
                    new DecorGlyph(FontAwesomeIcon.Egg, new Vector2(0.14f, 1f), 22f, Fx.Hex(0xFFADAD), 1f),
                    new DecorGlyph(FontAwesomeIcon.Egg, new Vector2(0.2f, 1f), 16f, Fx.Hex(0x9BF6FF), 1.4f),
                    new DecorGlyph(FontAwesomeIcon.Carrot, new Vector2(0.5f, 1f), 18f, Fx.Hex(0xF4A261), 2f),
                    new DecorGlyph(FontAwesomeIcon.Egg, new Vector2(0.8f, 1f), 18f, Fx.Hex(0xBDB2FF), 1.8f),
                    new DecorGlyph(FontAwesomeIcon.Egg, new Vector2(0.87f, 1f), 24f, Fx.Hex(0xFDFFB6), 1.2f),
                    new DecorGlyph(FontAwesomeIcon.Seedling, new Vector2(0.94f, 1f), 18f, Fx.Hex(0x40916C), 0.8f)) {
                    // Eggs wobble as if about to hatch.
                    Sway = 0.12f, SwaySpeed = 3f,
                },
                new TitleEffect("Happy Easter!", [Fx.Hex(0xFF8FAB), Fx.Hex(0xFFD166), Fx.Hex(0x80B918), Fx.Hex(0x9B8CFF)], TitleStyle.Wave),
            ];
        });

    public static readonly AnimationTheme Pride = new(
        "pride", "Pride Month", FontAwesomeIcon.Rainbow,
        new FixedPeriod(1, 6, 30, 6), 0,
        static () => [
            new BackdropEffect(Fx.Hex(0x732982), Fx.Hex(0x24408E)) { Alpha = 0.1f },
            new RainbowEffect(),
            new FloatingGlyphEffect("Hearts",
                [FontAwesomeIcon.Heart],
                RainbowEffect.PrideColors, 24) {
                Motion = GlyphMotion.Rise, SpawnRate = 2f, SpeedMin = 30f, SpeedMax = 60f,
                SizeMin = 10f, SizeMax = 20f, SwayAmp = 14f, Tilt = 0.2f, Pulse = 0.15f, Glow = 0.25f,
            },
            new ConfettiEffect(RainbowEffect.PrideColors, 90) { SpawnRate = 10f, Gravity = 45f },
            new TitleEffect("Happy Pride!", RainbowEffect.PrideColors, TitleStyle.Wave),
        ]);

    /// <summary>Children's Day as in Brazil (12/10).</summary>
    public static readonly AnimationTheme ChildrensDay = new(
        "childrensday", "Children's Day", FontAwesomeIcon.Child,
        new FixedPeriod(10, 10, 12, 10), 1,
        static () => {
            uint[] bright = [Fx.Hex(0xFF595E), Fx.Hex(0xFFCA3A), Fx.Hex(0x8AC926), Fx.Hex(0x1982C4), Fx.Hex(0x6A4C93), Fx.Hex(0xFF924C)];
            return [
                new BackdropEffect(Fx.Hex(0x9BF6FF), Fx.Hex(0xFDFFB6)) { Alpha = 0.12f },
                new BalloonEffect(bright),
                new FloatingGlyphEffect("Toys",
                    [FontAwesomeIcon.Gamepad, FontAwesomeIcon.PuzzlePiece, FontAwesomeIcon.Robot, FontAwesomeIcon.Rocket,
                     FontAwesomeIcon.IceCream, FontAwesomeIcon.DiceD20, FontAwesomeIcon.Futbol, FontAwesomeIcon.Gift],
                    bright, 12) {
                    Motion = GlyphMotion.Fall, SpawnRate = 0.9f, SpeedMin = 30f, SpeedMax = 55f,
                    SizeMin = 12f, SizeMax = 20f, SwayAmp = 16f, SpinMax = 1.5f, Alpha = 0.9f,
                },
                new ConfettiEffect(bright, 70) { SpawnRate = 6f },
                new TitleEffect("Happy Children's Day!", bright, TitleStyle.Wave),
            ];
        });

    public static readonly AnimationTheme[] All =
        [NewYear, Valentines, StPatricks, AprilFools, Easter, Pride, ChildrensDay, Halloween, Christmas];

    /// <summary>The theme active on <paramref name="date"/> (highest priority when periods overlap), or null.</summary>
    public static AnimationTheme? ActiveOn(DateOnly date) {
        AnimationTheme? best = null;
        foreach (var theme in All)
            if (theme.Period.Contains(date) && (best == null || theme.Priority > best.Priority))
                best = theme;
        return best;
    }
}

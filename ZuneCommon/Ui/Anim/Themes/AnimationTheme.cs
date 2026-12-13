using System;

using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// A seasonal theme: its default period and how to build its effects. Effects are created per scene
/// so each preview or screen owns its own particles.
/// </summary>
/// <param name="Priority">Wins when two periods overlap (New Year over Christmas).</param>
public sealed record AnimationTheme(
    string Id,
    string Name,
    FontAwesomeIcon Icon,
    ThemePeriod Period,
    int Priority,
    Func<IParticleEffect[]> CreateEffects);

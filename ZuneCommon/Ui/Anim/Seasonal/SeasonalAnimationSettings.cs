using System;
using System.Collections.Generic;

namespace ZuneCommon.Ui.Anim;

/// <summary>Where a host window draws the seasonal scene.</summary>
public enum SeasonalAnimationArea {
    /// <summary>Behind the sidebar navigation.</summary>
    Sidebar,
    /// <summary>Behind the page content.</summary>
    Content,
    /// <summary>Behind the whole window: sidebar and page content.</summary>
    Window,
}

/// <summary>
/// The user's choices for seasonal animations, kept in the plugin configuration (serializable).
/// Themes without an entry use their built-in period and are shown.
/// </summary>
public sealed class SeasonalAnimationSettings {
    public bool Enabled { get; set; } = true;
    public float Intensity { get; set; } = 0.6f;
    public SeasonalAnimationArea Area { get; set; } = SeasonalAnimationArea.Sidebar;
    public bool PauseWhenUnfocused { get; set; } = true;
    public List<SeasonalThemeSettings> Themes { get; set; } = new();

    public SeasonalThemeSettings? Find(string themeId) {
        foreach (var t in Themes)
            if (string.Equals(t.Id, themeId, StringComparison.OrdinalIgnoreCase))
                return t;
        return null;
    }

    /// <summary>The entry for <paramref name="theme"/>, created from its built-in period when missing.</summary>
    public SeasonalThemeSettings GetOrAdd(AnimationTheme theme) {
        var entry = Find(theme.Id);
        if (entry != null)
            return entry;

        entry = SeasonalThemeSettings.From(theme);
        Themes.Add(entry);
        return entry;
    }

    public bool IsShown(AnimationTheme theme) => Find(theme.Id)?.Enabled ?? true;

    public ThemePeriod PeriodOf(AnimationTheme theme) => Find(theme.Id)?.ToPeriod(theme.Period) ?? theme.Period;

    /// <summary>The shown theme whose (possibly edited) period holds <paramref name="date"/>; highest priority wins.</summary>
    public AnimationTheme? ActiveOn(DateOnly date) {
        AnimationTheme? best = null;
        foreach (var theme in AnimationThemes.All)
            if (IsShown(theme) && PeriodOf(theme).Contains(date) && (best == null || theme.Priority > best.Priority))
                best = theme;
        return best;
    }
}

/// <summary>One theme's overrides: shown or not, and a custom period.</summary>
public sealed class SeasonalThemeSettings {
    public string Id { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    /// <summary>False: the built-in period applies and the fields below are ignored.</summary>
    public bool CustomPeriod { get; set; }

    // Fixed period
    public int StartDay { get; set; } = 1;
    public int StartMonth { get; set; } = 1;
    public int EndDay { get; set; } = 1;
    public int EndMonth { get; set; } = 1;

    // Easter period
    public int DaysBefore { get; set; }
    public int DaysAfter { get; set; }

    public static SeasonalThemeSettings From(AnimationTheme theme) {
        var s = new SeasonalThemeSettings { Id = theme.Id };
        s.ResetPeriod(theme.Period);
        return s;
    }

    /// <summary>Copies the built-in period into the fields and turns the custom period off.</summary>
    public void ResetPeriod(ThemePeriod builtIn) {
        CustomPeriod = false;
        switch (builtIn) {
            case FixedPeriod f:
                (StartDay, StartMonth, EndDay, EndMonth) = (f.Start.Day, f.Start.Month, f.End.Day, f.End.Month);
                break;
            case EasterPeriod e:
                (DaysBefore, DaysAfter) = (e.DaysBefore, e.DaysAfter);
                break;
        }
    }

    /// <summary>The custom period in the shape of <paramref name="builtIn"/>, or <paramref name="builtIn"/> itself.</summary>
    public ThemePeriod ToPeriod(ThemePeriod builtIn) {
        if (!CustomPeriod)
            return builtIn;

        return builtIn switch {
            EasterPeriod => new EasterPeriod(Math.Clamp(DaysBefore, 0, 60), Math.Clamp(DaysAfter, 0, 60)),
            _ => new FixedPeriod(Valid(StartMonth, StartDay), Valid(EndMonth, EndDay)),
        };
    }

    private static MonthDay Valid(int month, int day) {
        month = Math.Clamp(month, 1, 12);
        // 2024 is a leap year: allows 29/02 (it falls back to 28/02 in other years).
        return new MonthDay(month, Math.Clamp(day, 1, DateTime.DaysInMonth(2024, month)));
    }
}

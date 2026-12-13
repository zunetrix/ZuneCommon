using System;

namespace ZuneCommon.Ui.Anim;

/// <summary>A day of the year, for a fixed period.</summary>
public readonly record struct MonthDay(int Month, int Day) {
    /// <summary>This day in <paramref name="year"/>; 29/02 falls back to 28/02 outside leap years.</summary>
    public DateOnly In(int year) => new(year, Month, Math.Min(Day, DateTime.DaysInMonth(year, Month)));

    public override string ToString() => $"{Day:00}/{Month:00}";
}

/// <summary>When a theme is active, as inclusive dates for a given year.</summary>
public abstract record ThemePeriod {
    /// <summary>The period that starts in <paramref name="year"/> (it may end the next year).</summary>
    public abstract (DateOnly Start, DateOnly End) ForYear(int year);

    public bool Contains(DateOnly date) {
        // A period that wraps the new year (31/12 - 02/01) started the year before.
        for (var year = date.Year - 1; year <= date.Year; year++) {
            var (start, end) = ForYear(year);
            if (date >= start && date <= end)
                return true;
        }
        return false;
    }
}

/// <summary>The same days every year. An end before the start wraps into the next year.</summary>
public sealed record FixedPeriod(MonthDay Start, MonthDay End) : ThemePeriod {
    public FixedPeriod(int startDay, int startMonth, int endDay, int endMonth)
        : this(new MonthDay(startMonth, startDay), new MonthDay(endMonth, endDay)) { }

    public override (DateOnly Start, DateOnly End) ForYear(int year) {
        var start = Start.In(year);
        var end = End.In(year);
        if (end < start)
            end = End.In(year + 1);
        return (start, end);
    }

    public override string ToString() => Start == End ? Start.ToString() : $"{Start} - {End}";
}

/// <summary>Around Easter Sunday, which moves every year (22/03 to 25/04).</summary>
public sealed record EasterPeriod(int DaysBefore, int DaysAfter) : ThemePeriod {
    public override (DateOnly Start, DateOnly End) ForYear(int year) {
        var easter = EasterSunday(year);
        return (easter.AddDays(-DaysBefore), easter.AddDays(DaysAfter));
    }

    /// <summary>Western (Gregorian) Easter Sunday: the anonymous Gregorian algorithm (Meeus/Jones/Butcher).</summary>
    public static DateOnly EasterSunday(int year) {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    public override string ToString() => $"{Days(DaysBefore)} before to {Days(DaysAfter)} after Easter Sunday";

    private static string Days(int n) => n == 1 ? "1 day" : $"{n} days";
}

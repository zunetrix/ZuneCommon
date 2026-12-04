using System;

namespace ZuneCommon.Extensions;

public static class ComparableExtensions {
    /// <summary>Limits <paramref name="value"/> to [<paramref name="min"/>, <paramref name="max"/>].</summary>
    public static T Clamp<T>(this T value, T min, T max) where T : IComparable<T> {
        if (value.CompareTo(min) < 0) return min;
        if (value.CompareTo(max) > 0) return max;
        return value;
    }

    /// <summary>Wraps around: below <paramref name="min"/> becomes <paramref name="max"/> and above <paramref name="max"/> becomes <paramref name="min"/>.</summary>
    public static T Cycle<T>(this T value, T min, T max) where T : IComparable<T> {
        if (value.CompareTo(min) < 0) return max;
        if (value.CompareTo(max) > 0) return min;
        return value;
    }
}

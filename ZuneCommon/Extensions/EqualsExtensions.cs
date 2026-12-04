using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ZuneCommon.Extensions;

public static class EqualsExtensions {

    /// <summary>
    /// Checks whether an object equals any of the specified objects
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="obj"></param>
    /// <param name="values"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAny<T>(this T obj, params T[] values) {
        return values.Any(x => EqualityComparer<T>.Default.Equals(x, obj));
    }

    /// <summary>
    /// Checks whether an object equals any of the specified objects
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="obj"></param>
    /// <param name="values"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAny<T>(this T obj, IEnumerable<T> values) {
        return values.Any(x => EqualityComparer<T>.Default.Equals(x, obj));
    }
}

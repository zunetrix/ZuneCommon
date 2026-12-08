using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ZuneCommon.Bars;

/// <summary>
/// The condition kinds the editor's condition builder offers, one per row type. Without a catalog the builder
/// shows only the expression text field.
/// </summary>
public interface IBarConditionCatalog {
    IReadOnlyList<BarConditionKind> Kinds { get; }
}

public enum BarConditionValueMode {
    /// <summary>No value: "In combat".</summary>
    None,
    /// <summary>Picked from <see cref="BarConditionKind.Values"/>: a character, a group.</summary>
    List,
    /// <summary>Typed: a name.</summary>
    Text,
}

/// <summary>A value of a <see cref="BarConditionValueMode.List"/> kind: what the expression stores, and what the combo shows.</summary>
public sealed record BarConditionValue(string Value, string Label);

/// <summary>
/// One row type of the condition builder. <see cref="Format"/> writes the expression of a value; <see cref="Parse"/>
/// reads it back (null when the text is not this kind), so an expression the builder wrote opens in the builder again.
/// </summary>
public sealed record BarConditionKind(
    string Id,
    string Label,
    BarConditionValueMode ValueMode,
    Func<string, string> Format,
    Func<string, string?> Parse,
    Func<IReadOnlyList<BarConditionValue>>? Values = null) {

    /// <summary>A kind without value, written as <paramref name="keyword"/> and also read from its aliases.</summary>
    public static BarConditionKind Keyword(string id, string label, string keyword, params string[] aliases) =>
        new(id, label, BarConditionValueMode.None,
            _ => keyword,
            text => text.Equals(keyword, StringComparison.OrdinalIgnoreCase)
                    || Array.Exists(aliases, a => text.Equals(a, StringComparison.OrdinalIgnoreCase))
                ? string.Empty
                : null);

    /// <summary>
    /// A kind with a value: <paramref name="format"/> writes it, and the first group of <paramref name="pattern"/>
    /// (matched against the whole text, case-insensitive) reads it back.
    /// </summary>
    public static BarConditionKind WithValue(string id, string label, BarConditionValueMode mode, Func<string, string> format,
        string pattern, Func<IReadOnlyList<BarConditionValue>>? values = null) {
        var regex = new Regex($"^(?:{pattern})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return new BarConditionKind(id, label, mode, format, text => {
            var match = regex.Match(text);
            return match.Success ? match.Groups[1].Value : null;
        }, values);
    }
}

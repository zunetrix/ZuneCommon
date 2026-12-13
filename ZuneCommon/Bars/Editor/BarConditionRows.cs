using System;
using System.Collections.Generic;
using System.Linq;

namespace ZuneCommon.Bars;

public enum BarConditionJoin {
    /// <summary>Every row is true (and).</summary>
    All,
    /// <summary>At least one row is true (or).</summary>
    Any,
}

public sealed class BarConditionRow {
    public bool Not { get; set; }
    public string KindId { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// The condition builder's view of an expression: rows of kinds joined by and/or, each optionally negated.
/// Expressions with parentheses, mixed and/or, or parts no kind reads stay text (advanced mode).
/// </summary>
public sealed class BarConditionRows {
    public BarConditionJoin Join { get; set; } = BarConditionJoin.All;
    public List<BarConditionRow> Rows { get; } = [];

    public string Format(IReadOnlyList<BarConditionKind> kinds) {
        var parts = new List<string>();
        foreach (var row in Rows) {
            var kind = kinds.FirstOrDefault(k => k.Id == row.KindId);
            if (kind == null)
                continue;
            var text = kind.Format(row.Value);
            parts.Add(row.Not ? $"not {text}" : text);
        }
        return string.Join(Join == BarConditionJoin.Any ? " or " : " and ", parts);
    }

    /// <summary>
    /// The rows as the builder shows them, for reading: "Character: Name and not In combat". List values show their label
    /// (a character's name, not its id); a value no longer in the list shows as stored.
    /// </summary>
    public string Describe(IReadOnlyList<BarConditionKind> kinds) {
        var parts = new List<string>();
        foreach (var row in Rows) {
            var kind = kinds.FirstOrDefault(k => k.Id == row.KindId);
            if (kind == null)
                continue;
            var text = kind.ValueMode switch {
                BarConditionValueMode.List =>
                    $"{kind.Label}: {kind.Values?.Invoke().FirstOrDefault(v => v.Value == row.Value)?.Label ?? row.Value}",
                BarConditionValueMode.Text => $"{kind.Label} \"{row.Value}\"",
                _ => kind.Label,
            };
            parts.Add(row.Not ? $"not {text}" : text);
        }
        return string.Join(Join == BarConditionJoin.Any ? " or " : " and ", parts);
    }

    public static bool TryParse(string? expression, IReadOnlyList<BarConditionKind> kinds, out BarConditionRows rows) {
        rows = new BarConditionRows();
        if (string.IsNullOrWhiteSpace(expression))
            return true;

        var ands = SplitTopLevel(expression, " and ", "&&");
        var ors = SplitTopLevel(expression, " or ", "||");
        if (ands.Count > 1 && ors.Count > 1)
            return false;

        rows.Join = ors.Count > 1 ? BarConditionJoin.Any : BarConditionJoin.All;
        foreach (var raw in ors.Count > 1 ? ors : ands) {
            var text = raw.Trim();
            var not = false;
            if (text.StartsWith("not ", StringComparison.OrdinalIgnoreCase)) {
                not = true;
                text = text[4..].Trim();
            } else if (text.StartsWith('!')) {
                not = true;
                text = text[1..].Trim();
            }

            if (text.Length == 0 || text.StartsWith('('))
                return false;

            BarConditionRow? row = null;
            foreach (var kind in kinds) {
                var value = kind.Parse(text);
                if (value != null) {
                    row = new BarConditionRow { Not = not, KindId = kind.Id, Value = value };
                    break;
                }
            }
            if (row == null)
                return false;
            rows.Rows.Add(row);
        }
        return true;
    }

    /// <summary>Splits on the delimiters outside double quotes and parentheses (case-insensitive).</summary>
    internal static List<string> SplitTopLevel(string text, params string[] delimiters) {
        var parts = new List<string>();
        var depth = 0;
        var inQuotes = false;
        var start = 0;

        for (var i = 0; i < text.Length; i++) {
            var c = text[i];
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (inQuotes) continue;
            if (c == '(') { depth++; continue; }
            if (c == ')') { depth--; continue; }
            if (depth != 0) continue;

            foreach (var delimiter in delimiters) {
                if (string.Compare(text, i, delimiter, 0, delimiter.Length, StringComparison.OrdinalIgnoreCase) == 0) {
                    parts.Add(text[start..i]);
                    start = i + delimiter.Length;
                    i = start - 1;
                    break;
                }
            }
        }
        parts.Add(text[start..]);
        return parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }
}

using System;
using System.Collections.Generic;

namespace ZuneCommon.Bars;

/// <summary>
/// Evaluates conditions through the host's evaluator and keeps each result for <see cref="MaxAge"/>:
/// the draw loop asks for every bar and item every frame, and evaluators usually parse the text on each call.
/// An evaluator that throws counts as false; the error is logged once per condition.
/// </summary>
public sealed class ConditionCache {
    private const int MaxEntries = 512;

    private readonly IBarConditionEvaluator? _evaluator;
    private readonly Dictionary<string, (bool Value, long At)> _results = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loggedErrors = new(StringComparer.Ordinal);

    public ConditionCache(IBarConditionEvaluator? evaluator) {
        _evaluator = evaluator;
    }

    public TimeSpan MaxAge { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>True when the host has an evaluator; without one every condition is true.</summary>
    public bool HasEvaluator => _evaluator != null;

    public bool Evaluate(string? condition) {
        if (_evaluator == null || string.IsNullOrWhiteSpace(condition))
            return true;

        var now = Environment.TickCount64;
        if (_results.TryGetValue(condition, out var cached) && now - cached.At < MaxAge.TotalMilliseconds)
            return cached.Value;

        bool value;
        try {
            value = _evaluator.Evaluate(condition);
        } catch (Exception ex) {
            value = false;
            if (_loggedErrors.Add(condition))
                ZuneCommonServices.Log.Error(ex, $"[Bars] condition failed: {condition}");
        }

        // conditions typed in an editor create one entry per keystroke
        if (_results.Count >= MaxEntries)
            _results.Clear();
        _results[condition] = (value, now);
        return value;
    }

    public void Clear() {
        _results.Clear();
        _loggedErrors.Clear();
    }
}

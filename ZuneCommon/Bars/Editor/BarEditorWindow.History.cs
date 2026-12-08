using System;
using System.Collections.Generic;
using System.Text.Json;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Bars;

/// <summary>
/// Undo and redo. Each change is a snapshot (JSON) of the bars it touched, before and after. A text being typed, a value
/// being dragged and other edits made while one control stays active are one step. Changes made outside the editor
/// (a config sync, the bar list) are not steps; undoing a step restores its bars as they were before it.
/// </summary>
public sealed partial class BarEditorWindow {
    private const int MaxHistory = 100;

    private sealed record HistoryEntry(Guid BarId, string Before, string After);

    private sealed class HistoryStep {
        public required List<HistoryEntry> Entries { get; init; }
        public Guid FocusBarId { get; init; }
    }

    private readonly List<HistoryStep> _undo = [];
    private readonly List<HistoryStep> _redo = [];

    // the current bar as it was at the end of the last frame: the "before" of the next change
    private string? _baseline;
    private Guid? _baselineBarId;
    private bool _changedThisFrame;
    // the last step was made while a control was active: further changes in that activation join it
    private bool _coalescing;
    // other bars an action is about to change (move to another bar), with their state before it
    private readonly List<(Guid BarId, string Before)> _otherBarsBefore = [];
    // -1 undo, +1 redo, run at the end of the frame (never while the tree is drawn)
    private int _pendingHistory;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    private static string Snapshot(BarConfig bar) => JsonSerializer.Serialize(bar);

    /// <summary>Call before an action that changes a bar other than the current one.</summary>
    private void RememberOtherBar(BarConfig bar) => _otherBarsBefore.Add((bar.Id, Snapshot(bar)));

    private void RecordChange() {
        _changedThisFrame = true;
        var bar = CurrentBar;
        var entries = new List<HistoryEntry>();

        if (bar != null) {
            var after = Snapshot(bar);
            if (_baselineBarId == bar.Id && _baseline != null && after != _baseline)
                entries.Add(new HistoryEntry(bar.Id, _baseline, after));
            _baseline = after;
            _baselineBarId = bar.Id;
        }

        foreach (var (barId, before) in _otherBarsBefore) {
            if (BarTree.FindBar(AllBars, barId) is not { } other)
                continue;
            var after = Snapshot(other);
            if (after != before)
                entries.Add(new HistoryEntry(barId, before, after));
        }
        _otherBarsBefore.Clear();

        if (entries.Count == 0)
            return;
        _redo.Clear();

        var active = ImGui.IsAnyItemActive();
        if (_coalescing && active && _undo.Count > 0 && entries.Count == 1 && _undo[^1].Entries is [var last] && last.BarId == entries[0].BarId) {
            _undo[^1].Entries[0] = last with { After = entries[0].After };
            return;
        }

        _undo.Add(new HistoryStep { Entries = entries, FocusBarId = bar?.Id ?? entries[0].BarId });
        if (_undo.Count > MaxHistory)
            _undo.RemoveAt(0);
        _coalescing = active;
    }

    private void EndFrameHistory() {
        if (!_changedThisFrame && CurrentBar is { } bar) {
            _baseline = Snapshot(bar);
            _baselineBarId = bar.Id;
        }
        _changedThisFrame = false;
        if (!ImGui.IsAnyItemActive())
            _coalescing = false;
    }

    private void ApplyPendingHistory() {
        var direction = _pendingHistory;
        _pendingHistory = 0;
        if (direction < 0)
            Step(_undo, _redo, before: true);
        else if (direction > 0)
            Step(_redo, _undo, before: false);
    }

    private void Step(List<HistoryStep> from, List<HistoryStep> to, bool before) {
        if (from.Count == 0)
            return;
        var step = from[^1];
        from.RemoveAt(from.Count - 1);

        foreach (var entry in step.Entries) {
            var index = IndexOfBar(entry.BarId);
            if (index < 0)
                continue; // the bar was deleted since
            var restored = JsonSerializer.Deserialize<BarConfig>(before ? entry.Before : entry.After);
            if (restored != null)
                AllBars[index] = restored;
        }
        to.Add(step);

        _barId = step.FocusBarId;
        _bars.Store.Save();
        if (CurrentBar is { } bar) {
            _baseline = Snapshot(bar);
            _baselineBarId = bar.Id;
        }
        _changedThisFrame = true;
        _coalescing = false;
    }

    private int IndexOfBar(Guid barId) {
        for (var i = 0; i < AllBars.Count; i++)
            if (AllBars[i].Id == barId)
                return i;
        return -1;
    }
}

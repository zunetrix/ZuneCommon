using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace ZuneCommon.Ui;

/// <summary>
/// Modal popup that edits one object: the caller renders the fields, the modal adds centered Save / Cancel buttons.
/// Call <see cref="Show(string, T, Action{ModalEditor{T}, T}, Action{T})"/> to open it and <see cref="Draw"/> every frame
/// (in the same window that calls Show).
/// </summary>
public class ModalEditor<T> where T : class {
    private readonly string _id;
    private string _title = "Edit";
    private T? _data;
    private bool _openRequested;
    private Action<T>? _onSave;
    private Action<ModalEditor<T>, T>? _contentRenderer;
    private Vector2 _minSize;

    public ModalEditor(string id = "##ModalEditor", Vector2? minSize = null) {
        _id = id;
        _minSize = minSize ?? ImGuiHelpers.ScaledVector2(400, 150);
    }

    public string SaveText { get; set; } = "Save";
    public string CancelText { get; set; } = "Cancel";

    /// <param name="title">Modal title.</param>
    /// <param name="data">Object to edit.</param>
    /// <param name="contentRenderer">Draws the fields inside the modal.</param>
    /// <param name="onSave">Called with <paramref name="data"/> when Save is clicked.</param>
    public void Show(string title, T data, Action<ModalEditor<T>, T> contentRenderer, Action<T> onSave) {
        _title = title;
        _data = data;
        _contentRenderer = contentRenderer;
        _onSave = onSave;
        _openRequested = true;
    }

    /// <inheritdoc cref="Show(string, T, Action{ModalEditor{T}, T}, Action{T})"/>
    /// <param name="minSize">Minimum modal size.</param>
    public void Show(string title, T data, Vector2 minSize, Action<ModalEditor<T>, T> contentRenderer, Action<T> onSave) {
        _minSize = minSize;
        Show(title, data, contentRenderer, onSave);
    }

    public void Draw() {
        var popupId = $"{_title}##{_id}";
        if (_openRequested) {
            ImGui.OpenPopup(popupId);
            _openRequested = false;
        }

        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowSizeConstraints(_minSize, new Vector2(float.MaxValue, float.MaxValue));

        if (!ImGui.BeginPopupModal(popupId, ImGuiWindowFlags.AlwaysAutoResize))
            return;

        if (_data != null && _contentRenderer != null)
            _contentRenderer.Invoke(this, _data);

        ImGui.NewLine();
        ImGui.Separator();
        ImGui.Spacing();

        // centered buttons
        var buttonWidth = 100f * ImGuiHelpers.GlobalScale;
        var totalWidth = 2 * buttonWidth + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (ImUi.GetWindowContentRegionWidth() - totalWidth) / 2f);

        if (ImGui.Button($"{SaveText}##ModalSave", new Vector2(buttonWidth, 0)) && _data != null) {
            _onSave?.Invoke(_data);
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();

        if (ImGui.Button($"{CancelText}##ModalCancel", new Vector2(buttonWidth, 0))) {
            ImGui.CloseCurrentPopup();
            _data = null;
        }

        ImGui.EndPopup();
    }
}

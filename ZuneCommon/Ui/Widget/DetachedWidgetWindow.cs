using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace ZuneCommon.Ui;

/// <summary>
/// The own window of a detached page. Closing it only hides it (the page stays detached and reopens here);
/// the title bar "dock" button moves the page back to its host.
/// </summary>
internal sealed class DetachedWidgetWindow : ThemedWindow {
    public WidgetEntry Entry { get; }
    private readonly string _backdropKey;

    public DetachedWidgetWindow(string ownerId, WidgetEntry entry, Action<WidgetEntry> dock)
        : base($"{entry.Title}{WindowIds.For($"Page_{ownerId}_{entry.Id}")}") {
        Entry = entry;
        _backdropKey = $"Page_{ownerId}_{entry.Id}";

        Size = entry.WindowSize * ImGuiHelpers.GlobalScale;
        SizeCondition = ImGuiCond.FirstUseEver;

        TitleBarButtons.Add(new TitleBarButton {
            AvailableClickthrough = false,
            Icon = FontAwesomeIcon.SignInAlt,
            ShowTooltip = () => ImUi.ToolTip("Dock back to the main window"),
            Click = _ => dock(Entry),
        });
    }

    public override void Draw() {
        var backdrop = WindowBackdrop.Current;
        backdrop?.BeginWindow(_backdropKey);
        try {
            Entry.Instance.Show();
            Entry.Instance.DrawInternal();
        } finally {
            backdrop?.EndWindow();
        }
    }

    public override void OnClose() {
        if (Entry.IsCreated)
            Entry.Instance.Hide();
        base.OnClose();
    }
}

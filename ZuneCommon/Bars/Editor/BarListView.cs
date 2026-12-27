using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>
/// The bars of a <see cref="BarEditorWindow"/>'s service as a table: reorder by the handle, turn on and off, see whether
/// each shows on this client, and new / paste / edit / copy / duplicate / delete. Draw it inside any window or page.
/// </summary>
public sealed class BarListView {
    private readonly BarEditorWindow _editor;
    private readonly DragOrder<Guid> _order = new();
    private readonly QoLBarImportDialog _qolImport;

    public BarListView(BarEditorWindow editor) {
        _editor = editor;
        _qolImport = new QoLBarImportDialog(editor.Bars);
    }

    private BarsService Bars => _editor.Bars;

    public void Draw() {
        var bars = Bars.Store.Bars;
        Action? deferred = null;

        if (ImUi.IconButton(FontAwesomeIcon.Plus, "newBar", "New bar"))
            deferred = () => _editor.Open(BarEditorWindow.CreateBar(bars));
        ImGui.SameLine();
        using (ImRaii.Disabled(!BarClipboard.HasBar)) {
            if (ImUi.IconButton(FontAwesomeIcon.Paste, "pasteBar", "Paste a copied bar as a new bar"))
                deferred = () => {
                    if (BarClipboard.TryGetBar(out var pasted)) {
                        BarsService.SetScreenPosition(pasted.Placement, BarsService.ScreenPosition(pasted.Placement) + new Vector2(20));
                        bars.Add(pasted);
                    }
                };
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileImport, "importQoL", "Import from QoL Bar: an export string, or the bars of the installed QoL Bar"))
            _qolImport.Open();
        _qolImport.Draw(imported => {
            foreach (var bar in imported) bars.Add(bar);
            Bars.Store.Save();
        });

        // no early return: the deferred new / paste above must still run when the list is empty
        if (bars.Count == 0)
            ImUi.TextMuted("No bars yet. Create one with +, paste a copied bar, or import from QoL Bar.");
        else
            DrawTable(bars, ref deferred);

        if (deferred != null) {
            deferred();
            Bars.Store.Save();
        }
    }

    private void DrawTable(IList<BarConfig> bars, ref Action? deferred) {
        using (var table = ImRaii.Table("##barList", 7, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit)) {
            if (table) {
                ImGui.TableSetupColumn("##order");
                ImGui.TableSetupColumn("Bar", ImGuiTableColumnFlags.WidthStretch, 1f);
                ImGui.TableSetupColumn("On");
                ImGui.TableSetupColumn("Locked");
                ImGui.TableSetupColumn("Here");
                ImGui.TableSetupColumn("Condition", ImGuiTableColumnFlags.WidthStretch, 1.5f);
                ImGui.TableSetupColumn("##actions");
                ImGui.TableHeadersRow();

                foreach (var bar in bars) {
                    using var id = ImRaii.PushId(bar.Id.ToString());
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    _order.Handle(bar.Id);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    if (ImGui.Selectable($"{(bar.Name.Length > 0 ? bar.Name : "(unnamed bar)")}##name", false, ImGuiSelectableFlags.AllowDoubleClick)
                        && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                        _editor.Open(bar);
                    if (ImGui.IsItemHovered())
                        ImUi.ToolTip($"{bar.Items.Count} item(s). Double-click to edit.");

                    ImGui.TableNextColumn();
                    var enabled = bar.Enabled;
                    if (ImGui.Checkbox("##enabled", ref enabled)) {
                        bar.Enabled = enabled;
                        Bars.Store.Save();
                    }
                    if (ImGui.IsItemHovered())
                        ImUi.ToolTip("Off: the bar is hidden on every client.");

                    ImGui.TableNextColumn();
                    var locked = bar.Locked;
                    if (ImGui.Checkbox("##locked", ref locked)) {
                        bar.Locked = locked;
                        Bars.Store.Save();
                    }
                    if (ImGui.IsItemHovered())
                        ImUi.ToolTip("Locked: the bar cannot be dragged to another place.");

                    ImGui.TableNextColumn();
                    var shown = Bars.IsShown(bar);
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(shown ? new Vector4(0.45f, 0.85f, 0.45f, 1f) : new Vector4(0.95f, 0.45f, 0.45f, 1f), shown ? "shown" : "hidden");

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    if (bar.Condition.Length == 0)
                        ImUi.TextMuted("always");
                    else
                        ImGui.TextUnformatted(_editor.DescribeCondition(bar.Condition));

                    ImGui.TableNextColumn();
                    if (ImUi.IconButton(FontAwesomeIcon.Edit, "edit", "Edit"))
                        _editor.Open(bar);
                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.Copy, "copy", "Copy the bar (paste it here or in another client)"))
                        BarClipboard.CopyBar(bar);
                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.Clone, "duplicate", "Duplicate")) {
                        var source = bar;
                        deferred = () => {
                            var copy = BarTree.Clone(source);
                            copy.Name = $"{source.Name} (copy)";
                            BarsService.SetScreenPosition(copy.Placement, BarsService.ScreenPosition(source.Placement) + new Vector2(20));
                            bars.Insert(bars.IndexOf(source) + 1, copy);
                        };
                    }
                    ImGui.SameLine();
                    if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "delete", "Delete the bar", ImUiTone.Danger)) {
                        var source = bar;
                        deferred = () => bars.Remove(source);
                    }
                }
            }
        }

        if (_order.End(bars))
            Bars.Store.Save();
    }
}

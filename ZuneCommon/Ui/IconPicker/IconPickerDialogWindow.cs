using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Extensions;
using ZuneCommon.Util;

namespace ZuneCommon.Ui;

/// <summary>
/// Searchable game icon picker. Register it like any window, then call <see cref="Open(uint?, Action{uint})"/>:
/// the callback receives the picked icon id. With a <see cref="CustomIconFolder"/> it also offers the images in it, and
/// adds others to it. The icon index is built in the background the first time the window opens.
/// </summary>
// based on:
// QoLBar IconBrowser: https://github.com/UnknownX7/QoLBar/blob/f80d64ab064e4e7574a42b2efc678beebdcb1af9/UI/IconBrowserUI.cs
// Dalamud IconBrowserWidget: https://github.com/goatcorp/Dalamud/blob/deef16cdd742ca9faa403e388602795e9d3b54e9/Dalamud/Interface/Internal/Windows/Data/Widgets/IconBrowserWidget.cs#L16
public class IconPickerDialogWindow : ThemedWindow {
    private uint? CurrentIconId { get; set; }
    private string searchText = string.Empty;
    private string _customSearch = string.Empty;
    private bool showIconNames = false;
    private Action<IconPick>? Callback { get; set; }
    // set by the caller that takes images too; null = game icons only
    private CustomIconFolder? _customIcons;
    private bool _showCustom;
    private string? _customError;
    private readonly FileDialogService? _fileDialogs;
    private readonly IconPickerIndex iconInfoIndex = new();
    private List<IconInfo> searchedIconInfo = new();
    private IconInfoCategory? _selectedCategory = null;
    private IconInfoCategory? selectedCategory {
        get { return _selectedCategory; }
        set {
            _selectedCategory = value;
            RefreshSearch();
        }
    }

    private float _sidebarWidth = 220f;

    /// <param name="fileDialogs">For "Add image..." in the custom images; null = no such button.</param>
    public IconPickerDialogWindow(FileDialogService? fileDialogs = null) : base($"Icon Picker{WindowIds.For("IconPickerDialogWindow")}") {
        _fileDialogs = fileDialogs;
        Size = ImGuiHelpers.ScaledVector2(650, 480);
        SizeCondition = ImGuiCond.FirstUseEver;

        Flags = ImGuiWindowFlags.NoScrollbar;
        // SizeConstraints = new WindowSizeConstraints {
        //     MinimumSize = ImGuiHelpers.ScaledVector2(450, 300),
        //     MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        // };
    }

    private void RefreshSearch() {
        if (searchText == string.Empty) {
            searchedIconInfo = iconInfoIndex.All(selectedCategory);
        } else {
            searchedIconInfo = iconInfoIndex.NameSearch(searchText, selectedCategory);
        }
    }

    public override void OnOpen() {
        // indexed on first open, not on creation: a window registered eagerly costs nothing until it is shown
        iconInfoIndex.StartIndexing(RefreshSearch);
        base.OnOpen();
    }

    public override void OnClose() {
        // closed without picking: drop the caller's callback (and what it captured)
        Callback = null;
        base.OnClose();
    }

    public void Open(Action<uint> callback) => Open(null, callback);

    public void Open(uint? initialIcon, Action<uint> callback) =>
        Open(initialIcon is { } id ? new IconPick(id) : null, null, pick => callback(pick.IconId));

    /// <param name="initial">The current icon; an image (or <see cref="IconPick.AnyImage"/>) opens the picker on the custom images.</param>
    /// <param name="customIcons">Offers the images of this folder too, in a "Custom images" category; null = game icons only.</param>
    public void Open(IconPick? initial, CustomIconFolder? customIcons, Action<IconPick> callback) {
        CurrentIconId = initial is { File: null } pick ? pick.IconId : null;
        Callback = callback;
        _customIcons = customIcons;
        _showCustom = customIcons != null && initial?.File != null;
        _customError = null;
        customIcons?.Refresh();

        IsOpen = true;
        BringToFront();
    }

    public override void Draw() {
        float iconSize = 48 * ImGuiHelpers.GlobalScale;

        DrawCategorySidebar();
        ImGui.SameLine();
        DrawSidebarSplitter();
        ImGui.SameLine();
        DrawContentPane(iconSize);
    }

    private void DrawCategorySidebar() {
        float width = _sidebarWidth * ImGuiHelpers.GlobalScale;
        using var child = ImRaii.Child("Search##CategoryTree", new Vector2(width, -1), true);
        if (!child) return;

        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick
            | ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
        if (selectedCategory == null && !_showCustom) { flags |= ImGuiTreeNodeFlags.Selected; }
        ImGui.TreeNodeEx("All", flags);
        if (ImGui.IsItemClicked()) {
            _showCustom = false;
            selectedCategory = null;
            ImGui.CloseCurrentPopup();
        }
        if (_customIcons != null) {
            ImGui.TreeNodeEx("Custom images", _showCustom ? flags | ImGuiTreeNodeFlags.Selected : flags & ~ImGuiTreeNodeFlags.Selected);
            if (ImGui.IsItemClicked())
                _showCustom = true;
            ImGui.Separator();
        }
        foreach (var categoryTree in iconInfoIndex.CategoryRoots()) {
            DrawCategoryGroupTree(categoryTree);
        }
    }

    private void DrawSidebarSplitter() {
        const float minSidebarPx = 120f;
        const float maxSidebarPx = 500f;

        var splitterWidth = 6f * ImGuiHelpers.GlobalScale;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            ImGui.InvisibleButton("##CategorySplitter", new Vector2(splitterWidth, -1));

            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);

            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                _sidebarWidth += ImGui.GetIO().MouseDelta.X / ImGuiHelpers.GlobalScale;
                _sidebarWidth = MathF.Max(minSidebarPx, MathF.Min(_sidebarWidth, maxSidebarPx));
            }
        }
    }

    private void DrawContentPane(float iconSize) {
        using var rightChild = ImRaii.Child("RightSide##IconPicker", new Vector2(0, -1), false);
        if (!rightChild) return;

        if (_showCustom && _customIcons != null) {
            DrawCustomIcons(_customIcons, iconSize);
            return;
        }

        var searchHint = selectedCategory == null ? "Search" : $"Search {selectedCategory}";

        float checkboxWidth = ImGui.CalcTextSize("Show Icon Tags").X + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X * 3;
        float inputWidth = MathF.Max(100f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X - checkboxWidth);

        ImGui.SetNextItemWidth(inputWidth);
        if (ImGui.InputTextWithHint("###iconsearch", searchHint, ref searchText, 255)) {
            RefreshSearch();
        }

        ImGui.SameLine();
        ImGui.Checkbox("Show Icon Tags", ref showIconNames);

        using (var child = ImRaii.Child("Search##IconList", new Vector2(0, -1), false)) {
            if (child) {
                var columns = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().WindowPadding.X) / (iconSize + ImGui.GetStyle().ItemSpacing.X)));
                if (iconInfoIndex.State == IconPickerIndex.IndexState.INDEXED) {
                    DrawSearchResults(iconSize, columns);
                } else {
                    var spinner = "|/-\\"[(int)(ImGui.GetTime() / 0.05f) % 3];
                    ImGui.Text($"Indexing... {spinner}");
                }
            }
        }
    }

    private void DrawCategoryGroupTree(IconInfoCategoryGroup categoryGroup) {
        ImGui.PushID(categoryGroup.Category.ToString());
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (!_showCustom && selectedCategory == categoryGroup.Category) {
            flags |= ImGuiTreeNodeFlags.Selected;
        }
        if (categoryGroup.SubcategoryIconInfos.Count == 0) {
            flags |= ImGuiTreeNodeFlags.Leaf;
        }

        bool categoryOpen = ImGui.TreeNodeEx(categoryGroup.Category.ToString(), flags);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) {
            _showCustom = false;
            selectedCategory = categoryGroup.Category;
            ImGui.CloseCurrentPopup();
        }
        if (categoryOpen) {
            foreach (var (subcategory, _) in categoryGroup.SubcategoryIconInfos) {
                var subFlags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick
                    | ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
                if (!_showCustom && selectedCategory == subcategory) {
                    subFlags |= ImGuiTreeNodeFlags.Selected;
                }

                ImGui.TreeNodeEx(subcategory.ToString(), subFlags);
                if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) {
                    _showCustom = false;
                    selectedCategory = subcategory;
                    ImGui.CloseCurrentPopup();
                }
            }
            ImGui.TreePop();
        }
        ImGui.PopID();
    }

    private void DrawSearchResults(float iconSize, int columns) {
        var lineHeight = iconSize + ImGui.GetStyle().ItemSpacing.Y;
        ImGuiClip.ClippedDraw(searchedIconInfo, (namedIcon) => {
            ZuneCommonServices.TextureProvider.DrawIcon(namedIcon.IconId, new Vector2(iconSize));

            if (ImGui.IsItemHovered()) {
                ImGui.BeginTooltip();

                if (ImGui.IsMouseDown(ImGuiMouseButton.Right)) {
                    // Icon Preview
                    ZuneCommonServices.TextureProvider.DrawIcon(namedIcon.IconId, new Vector2(300 * ImGuiHelpers.GlobalScale));
                } else {
                    // Icon Details
                    ImGui.Text($"Icon Id: {namedIcon.IconId}");
                    ImGui.Text($"Middle-Click to open in browser");

                    if (showIconNames) {
                        var columns = 3;
                        var currentColumn = 0;
                        foreach (var name in namedIcon.Names) {
                            ImGui.Text(name);
                            if (currentColumn > columns) {
                                currentColumn = 0;
                            } else {
                                ImGui.SameLine();
                                currentColumn += 1;
                            }
                        }
                    }
                }
                ImGui.EndTooltip();
            }
            if (ImGui.IsItemClicked())
                Pick(new IconPick(namedIcon.IconId));
            if (ImGui.IsItemClicked(ImGuiMouseButton.Middle)) {
                WindowsApi.OpenUrl(GetXivApiIconUrl(namedIcon.IconId));
            }

        }, columns, lineHeight);
    }

    private void Pick(IconPick pick) {
        if (Callback is not { } callback)
            return;
        CurrentIconId = pick.File == null ? pick.IconId : null;
        Callback = null;
        IsOpen = false;
        callback(pick);
    }

    /// <summary>Picks an image file, starting in the icon folder; one from elsewhere is copied there.</summary>
    private void AddImage(FileDialogService dialogs, CustomIconFolder folder) {
        _customError = null;
        folder.EnsureExists(); // the dialog starts in it
        var callback = Callback;
        dialogs.FileDialogManager.OpenFileDialog("Add an icon image", CustomIconFolder.DialogFilter, (ok, paths) => {
            // the picker was closed, or opened for something else, while the dialog was open: nothing to apply it to
            if (!ok || paths.Count == 0 || callback == null || Callback != callback)
                return;
            try {
                Pick(new IconPick(0, folder.Add(paths[0])));
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                ZuneCommonServices.Log.Error(e, $"Failed to add the icon image {paths[0]}");
                _customError = $"Could not add the image: {e.Message}";
            }
        }, 1, folder.FolderPath);
    }

    private void DrawCustomIcons(CustomIconFolder folder, float iconSize) {
        if (_fileDialogs != null) {
            if (ImUi.ButtonStyled("Add image...##customIcons", ImUiTone.Primary))
                AddImage(_fileDialogs, folder);
            if (ImGui.IsItemHovered())
                ImUi.ToolTip("Picks an image file and uses it. One from another folder is copied to the icon folder.");
            ImGui.SameLine();
        }
        if (ImGui.Button("Refresh##customIcons"))
            folder.Refresh();
        ImGui.SameLine();
        if (ImGui.Button("Open folder##customIcons") && folder.EnsureExists())
            WindowsApi.OpenFolder(folder.FolderPath);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##customIconSearch", "Search file names", ref _customSearch, 255);

        if (_customError != null)
            ImGui.TextColored(ImUi.ToneColor(ImUiTone.Danger), _customError);

        if (folder.Files.Count == 0) {
            ImUi.TextMuted("No images yet. Add one, or put png, jpg, bmp, gif, webp or tif files in the folder and Refresh.");
            return;
        }

        using var child = ImRaii.Child("##customIconList", new Vector2(0, -1), false);
        if (!child) return;

        var files = _customSearch.Length == 0
            ? folder.Files
            : folder.Files.Where(f => f.Contains(_customSearch, StringComparison.OrdinalIgnoreCase)).ToList();
        var columns = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().WindowPadding.X) / (iconSize + ImGui.GetStyle().ItemSpacing.X)));
        ImGuiClip.ClippedDraw(files, file => {
            using var id = ImRaii.PushId(file);
            if (ImGui.InvisibleButton("##customIcon", new Vector2(iconSize)))
                Pick(new IconPick(0, file));
            CustomIconFolder.Draw(ImGui.GetWindowDrawList(), folder, file, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(Vector4.One));
            if (!ImGui.IsItemHovered())
                return;

            using var tooltip = ImRaii.Tooltip();
            if (ImGui.IsMouseDown(ImGuiMouseButton.Right)) {
                ImGui.Dummy(new Vector2(300 * ImGuiHelpers.GlobalScale));
                CustomIconFolder.Draw(ImGui.GetWindowDrawList(), folder, file, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(Vector4.One));
            } else {
                ImGui.TextUnformatted(file);
            }
        }, columns, iconSize + ImGui.GetStyle().ItemSpacing.Y);
    }

    private static string GetXivApiIconUrl(uint iconId) {
        var iconGroup = iconId - (iconId % 1000);
        return $"https://v2.xivapi.com/api/asset/ui/icon/{iconGroup:D6}/{iconId:D6}.tex?format=png";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;

using ZuneCommon.Extensions;

namespace ZuneCommon.Ui;

/// <summary>
/// One shared ImGui <see cref="FileDialogManager"/> with sidebar helpers (pinned folders, Windows Quick Access).
/// Call <see cref="Draw"/> every frame, from the plugin's UI draw.
/// </summary>
public class FileDialogService {
    public FileDialogManager FileDialogManager { get; }

    /// <param name="pinnedFolders">Folders shown in the sidebar; see <see cref="OverwriteCustomPinnedFolders"/>.</param>
    public FileDialogService(List<string>? pinnedFolders = null) {
        FileDialogManager = new FileDialogManager {
            // no title bar: if the dialog is closed while collapsed, its callback is never invoked
            AddedWindowFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse,
        };

        if (pinnedFolders != null)
            OverwriteCustomPinnedFolders(pinnedFolders);
    }

    public void Draw() => FileDialogManager.Draw();

    /// <summary>
    /// Replaces the sidebar items with <paramref name="pinnedFolders"/>.
    /// Folders that no longer exist are removed from the list itself, so a list kept in the config is cleaned too.
    /// </summary>
    public void OverwriteCustomPinnedFolders(List<string> pinnedFolders) {
        pinnedFolders.RemoveAll(path => !Directory.Exists(path));
        ClearCustomFavoriteFolders();

        foreach (var (path, idx) in pinnedFolders.WithIndex()) {
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            FileDialogManager.CustomSideBarItems.Add(($"{name}##pinned{idx}", path, FontAwesomeIcon.Folder, -1));
        }
    }

    public void ClearCustomFavoriteFolders() => FileDialogManager.CustomSideBarItems.Clear();

    /// <summary>Hides the default Quick Access entries of the dialog sidebar.</summary>
    public void RemoveWindowsQuickAccessFolders() {
        foreach (var name in new[] { "Favorites", "Downloads", "Documents", "Videos", "Music", "Pictures" })
            FileDialogManager.CustomSideBarItems.Add((name, string.Empty, 0, -1));
    }

    public void AddWindowsUserPinnedFolders() {
        foreach (var (name, path) in GetWindowsUserPinnedFolders())
            FileDialogManager.CustomSideBarItems.Add((name, path, FontAwesomeIcon.Folder, -1));
    }

    public void RemoveWindowsUserPinnedFolders() {
        foreach (var (name, _) in GetWindowsUserPinnedFolders())
            FileDialogManager.CustomSideBarItems.Add((name, string.Empty, 0, -1));
    }

    /// <summary>Folders pinned to Windows Quick Access; empty when the shell is not available (e.g. Wine).</summary>
    private static List<(string Name, string Path)> GetWindowsUserPinnedFolders() {
        var folders = new List<(string Name, string Path)>();
        try {
            var shellAppType = Type.GetTypeFromProgID("Shell.Application");
            if (shellAppType == null)
                return folders;

            var shell = Activator.CreateInstance(shellAppType);
            var quickAccess = shellAppType.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell,
                ["shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}"]);
            if (quickAccess == null)
                return folders;

            foreach (var item in ((dynamic)quickAccess).Items()) {
                if (!item.IsLink && !item.IsFolder)
                    continue;

                folders.Add(((string)item.Name, (string)item.Path));
            }
        } catch (Exception ex) {
            ZuneCommonServices.Log.Debug(ex, "FileDialogService: could not read the Windows Quick Access folders");
        }

        return folders;
    }
}

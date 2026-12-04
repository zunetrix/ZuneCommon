using System;
using System.IO;
using System.Threading;

using Microsoft.Win32;

namespace ZuneCommon.Ui;

/// <summary>
/// Native Windows file dialogs, shown on a background STA thread so the game keeps running.
/// Callbacks run on that thread: use <c>IFramework.RunOnFrameworkThread</c> before touching game or UI state.
/// They are not available on every platform (e.g. Wine): offer <see cref="FileDialogService"/> as an alternative.
/// </summary>
public static class NativeFileDialogs {
    /// <param name="callback">(confirmed, first file, all files)</param>
    /// <param name="filter">Windows filter syntax, e.g. <c>"Json (*.json)|*.json"</c>.</param>
    public static void OpenFile(Action<bool, string, string[]> callback, string? initialDirectory, bool multiselect = true, string? filter = null) =>
        RunSta(() => {
            var dialog = new OpenFileDialog {
                RestoreDirectory = true,
                CheckFileExists = true,
                Multiselect = multiselect,
                InitialDirectory = initialDirectory,
            };
            if (filter != null) dialog.Filter = filter;

            callback(dialog.ShowDialog() == true, dialog.FileName, dialog.FileNames);
        });

    /// <param name="callback">(confirmed, file)</param>
    public static void SaveFile(Action<bool, string> callback, string? initialDirectory, string? fileName = null, string? filter = null, string? defaultExt = null) =>
        RunSta(() => {
            var dialog = new SaveFileDialog {
                RestoreDirectory = true,
                AddExtension = true,
                OverwritePrompt = true,
                InitialDirectory = initialDirectory,
            };
            if (fileName != null) dialog.FileName = fileName;
            if (filter != null) dialog.Filter = filter;
            if (defaultExt != null) dialog.DefaultExt = defaultExt;

            callback(dialog.ShowDialog() == true, dialog.FileName);
        });

    /// <param name="callback">(true when confirmed, null when cancelled; folder)</param>
    public static void PickFolder(Action<bool?, string?> callback, string? initialDirectory) =>
        RunSta(() => {
            var picker = new FolderPicker();
            if (Directory.Exists(initialDirectory))
                picker.InputPath = initialDirectory;

            callback(picker.ShowDialog(ZuneCommonServices.PluginInterface.UiBuilder.WindowHandlePtr), picker.ResultPath);
        });

    private static void RunSta(Action action) {
        var thread = new Thread(() => {
            try {
                action();
            } catch (Exception ex) {
                ZuneCommonServices.Log.Error(ex, "NativeFileDialogs: dialog failed");
            }
        }) {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}

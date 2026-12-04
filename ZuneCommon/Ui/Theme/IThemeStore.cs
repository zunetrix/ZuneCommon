using System.Collections.Generic;

namespace ZuneCommon.Ui;

/// <summary>
/// Source of the selected theme and the user's custom themes, usually the plugin configuration.
/// <see cref="ThemeManager"/> reads it every frame, so edits and config syncs apply without a refresh.
/// </summary>
public interface IThemeStore {
    string SelectedThemeId { get; }

    IReadOnlyList<UiTheme> CustomThemes { get; }
}

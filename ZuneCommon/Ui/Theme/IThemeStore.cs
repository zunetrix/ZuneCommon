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

/// <summary>
/// A theme store <see cref="ThemeEditor"/> can change. A configuration usually implements it with a
/// <c>SelectedThemeId</c> property and a <c>List&lt;UiTheme&gt;</c> exposed through both interfaces.
/// </summary>
public interface IEditableThemeStore : IThemeStore {
    new string SelectedThemeId { get; set; }

    new IList<UiTheme> CustomThemes { get; }
}

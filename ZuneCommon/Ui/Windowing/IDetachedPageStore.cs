using System.Collections.Generic;

namespace ZuneCommon.Ui;

/// <summary>
/// Persists which pages the user detached into their own window (keys are "ownerId/pageId").
/// Usually implemented by the plugin configuration.
/// </summary>
public interface IDetachedPageStore {
    ICollection<string> DetachedPages { get; }

    void Save();
}

using System.Collections.Generic;

using Microsoft.Extensions.DependencyInjection;

using ZuneCommon.Game;

namespace ZuneCommon.Bars;

/// <summary>Where the bars live, usually the plugin configuration.</summary>
public interface IBarStore {
    IList<BarConfig> Bars { get; }

    /// <summary>Called after a change the bars made themselves, such as dragging a bar to a new place.</summary>
    void Save();
}

/// <summary>Runs the text of a button. Without one, <see cref="ChatCommandRunner"/> sends it as chat input.</summary>
public interface IBarCommandRunner {
    /// <param name="text">The lines to run, without blank lines and // comments, joined with '\n'.</param>
    void Run(string text, BarItem source);
}

/// <summary>Evaluates the condition of bars and items. Without one, every bar and item is shown.</summary>
public interface IBarConditionEvaluator {
    /// <summary>Called on the framework thread, at most every <see cref="ConditionCache.MaxAge"/> per distinct condition.</summary>
    bool Evaluate(string condition);
}

/// <summary>Sends each line as chat input, as if typed: commands run, other text is said in the current channel.</summary>
public sealed class ChatCommandRunner : IBarCommandRunner {
    public void Run(string text, BarItem source) {
        foreach (var line in text.Split('\n'))
            Chat.SendMessage(line.Trim());
    }
}

public static class BarsServiceCollectionExtensions {
    /// <summary>
    /// Registers <see cref="BarsService"/>. Register an <see cref="IBarStore"/> too, and optionally an
    /// <see cref="IBarCommandRunner"/> and an <see cref="IBarConditionEvaluator"/>. Call <see cref="BarsService.Draw"/>
    /// from the UiBuilder draw event.
    /// </summary>
    public static IServiceCollection AddBars(this IServiceCollection services) {
        services.AddSingleton<BarsService>();
        return services;
    }
}

/// <summary>Splits button text into the lines that run.</summary>
public static class BarCommandText {
    public static List<string> Lines(string? text) {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text))
            return lines;

        foreach (var raw in text.Split('\n')) {
            var line = raw.TrimEnd('\r');
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed.StartsWith("//"))
                continue;
            lines.Add(line);
        }
        return lines;
    }
}

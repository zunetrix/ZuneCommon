using System;
using System.Collections.Generic;

using Dalamud.Game.Command;
using Dalamud.Plugin.Services;

namespace ZuneCommon.Commands;

/// <summary>
/// Registers the plugin's slash commands with Dalamud and remembers them, so they can all be removed
/// (on dispose, or to re-register after the user changed aliases). Names already taken are skipped with a warning.
/// </summary>
public sealed class SlashCommands : IDisposable {
    private readonly ICommandManager _commandManager;
    private readonly IPluginLog _log;
    private readonly List<string> _registered = new();

    public IReadOnlyList<string> Registered => _registered;

    public SlashCommands(ICommandManager commandManager, IPluginLog log) {
        _commandManager = commandManager;
        _log = log;
    }

    /// <returns>False when the name is taken or Dalamud refused it.</returns>
    public bool Add(string command, IReadOnlyCommandInfo.HandlerDelegate handler, string helpMessage, bool showInHelp = true) {
        if (_commandManager.Commands.ContainsKey(command)) {
            _log.Warning($"[SlashCommands] '{command}' is already registered.");
            return false;
        }

        try {
            _commandManager.AddHandler(command, new CommandInfo(handler) {
                HelpMessage = helpMessage,
                ShowInHelp = showInHelp,
            });
            _registered.Add(command);
            return true;
        } catch (Exception ex) {
            _log.Warning(ex, $"[SlashCommands] Failed to register '{command}'.");
            return false;
        }
    }

    public void RemoveAll() {
        foreach (var command in _registered)
            _commandManager.RemoveHandler(command);
        _registered.Clear();
    }

    public void Dispose() => RemoveAll();
}

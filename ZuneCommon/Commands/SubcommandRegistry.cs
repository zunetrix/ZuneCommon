using System;
using System.Collections.Generic;
using System.Linq;

using ZuneCommon.Game;

namespace ZuneCommon.Commands;

/// <summary>Chat texts of <see cref="SubcommandRegistry"/>. Defaults are English; set them to translated text.</summary>
public sealed class CommandTexts {
    /// <summary>{0}: usage.</summary>
    public string InvalidArguments { get; set; } = "Invalid arguments. Usage: {0}";
    /// <summary>{0}: subcommand names.</summary>
    public string ExpectedOneOf { get; set; } = "expected one of: {0}";
    /// <summary>{0}: typed name, {1}: root command.</summary>
    public string Unrecognized { get; set; } = "Unrecognized subcommand: '{0}'. Type {1} help for the list.";
    /// <summary>{0}: root command, {1}: subcommand, {2}: error message.</summary>
    public string Failed { get; set; } = "{0} {1} failed: {2}";
    /// <summary>{0}: root command, {1}: subcommand names.</summary>
    public string HelpList { get; set; } = "{0} subcommands: {1}";
    /// <summary>{0}: root command.</summary>
    public string HelpHint { get; set; } = "{0} help <subcommand> for its usage.";
    /// <summary>{0}: aliases.</summary>
    public string HelpAliases { get; set; } = "(aliases: {0})";
}

/// <summary>
/// The subcommands of one slash command (e.g. "/mop"), by name and alias. <see cref="Execute"/> validates the
/// argument count, prints the usage on errors and runs the handler; "&lt;root&gt; help [command]" is built in.
/// Register every subcommand, then call <see cref="Build"/>.
/// </summary>
public sealed class SubcommandRegistry {
    private readonly List<Subcommand> _commands = new();
    private readonly Dictionary<string, Subcommand> _byName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The slash command these are subcommands of, e.g. "/mop".</summary>
    public string Root { get; }

    public CommandTexts Texts { get; set; } = new();

    public IReadOnlyList<Subcommand> Commands => _commands;

    public SubcommandRegistry(string root) {
        Root = root;
    }

    public Subcommand Add(string name, Action<CommandContext>? handler = null) {
        var command = new Subcommand(Root, name, handler);
        _commands.Add(command);
        return command;
    }

    /// <summary>Indexes names and aliases; call after every group registered (aliases are set fluently after Add).</summary>
    public void Build() {
        _byName.Clear();
        foreach (var command in _commands) {
            foreach (var key in command.Aliases.Prepend(command.Name)) {
                if (!_byName.TryAdd(key, command))
                    ZuneCommonServices.Log.Error($"[SubcommandRegistry] duplicate subcommand or alias '{key}' ({command.Name} / {_byName[key].Name})");
            }
        }
    }

    public bool TryGet(string name, out Subcommand command) => _byName.TryGetValue(name, out command!);

    /// <summary>Metadata of type <typeparamref name="T"/> of every subcommand (and nested subcommand), in registration order.</summary>
    public IEnumerable<T> Metadata<T>() {
        foreach (var command in _commands) {
            foreach (var item in command.Metadata.OfType<T>())
                yield return item;
            foreach (var child in command.DistinctChildren) {
                foreach (var item in child.Metadata.OfType<T>())
                    yield return item;
            }
        }
    }

    /// <summary>Runs an already parsed call (args[0] is the subcommand name).</summary>
    /// <returns>False when the subcommand is unknown (an error was printed).</returns>
    public bool Execute(IReadOnlyList<string> args) {
        var name = args[0];
        if (name.Equals("help", StringComparison.OrdinalIgnoreCase)) {
            PrintHelp(args.Count > 1 ? args[1] : null);
            return true;
        }

        if (!_byName.TryGetValue(name, out var command)) {
            Chat.PrintError(string.Format(Texts.Unrecognized, name, Root));
            return false;
        }

        // descend into nested subcommands ("/mop plugin update ...")
        while (command.Children.Count > 0 && args.Count > command.Depth + 1
               && command.Children.TryGetValue(args[command.Depth + 1], out var child))
            command = child;

        var context = new CommandContext(args, command, Texts);
        if (command.Handler == null || args.Count - 1 - command.Depth < command.RequiredArgs) {
            if (command.Handler == null && command.Children.Count > 0)
                context.Fail(string.Format(Texts.ExpectedOneOf, string.Join(", ", command.DistinctChildren.Where(c => !c.IsHidden).Select(c => c.Name))));
            else
                context.Fail();
            return true;
        }

        try {
            command.Handler(context);
        } catch (Exception ex) {
            ZuneCommonServices.Log.Error(ex, $"[{Root} {name}] failed");
            Chat.PrintError(string.Format(Texts.Failed, Root, name, ex.Message));
        }
        return true;
    }

    private void PrintHelp(string? name) {
        if (name != null && _byName.TryGetValue(name, out var command)) {
            var aliases = command.Aliases.Count > 0 ? "  " + string.Format(Texts.HelpAliases, string.Join(", ", command.Aliases)) : string.Empty;
            Chat.Print($"{command.Usage}{aliases}");
            if (command.Description != null)
                Chat.Print($"  {command.Description}");
            foreach (var child in command.DistinctChildren.Where(c => !c.IsHidden))
                Chat.Print($"  {child.Usage}");
            return;
        }

        Chat.Print(string.Format(Texts.HelpList, Root, string.Join(", ", _commands.Where(c => !c.IsHidden).Select(c => c.Name))));
        Chat.Print(string.Format(Texts.HelpHint, Root));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace ZuneCommon.Commands;

/// <summary>
/// One "&lt;root&gt; &lt;name&gt;" subcommand: aliases, required argument count, handler and nested subcommands.
/// <see cref="Metadata"/> holds the plugin's own help entries (e.g. for a help page or autocomplete).
/// </summary>
public sealed class Subcommand {
    private readonly List<string> _aliases = new();
    private string? _usage;

    public string Name { get; }
    public string Root { get; }
    public Subcommand? Parent { get; private init; }
    public IReadOnlyList<string> Aliases => _aliases;

    /// <summary>Arguments required after the subcommand name (checked before the handler runs).</summary>
    public int RequiredArgs { get; private set; }
    public Action<CommandContext>? Handler { get; private set; }

    public Dictionary<string, Subcommand> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Plugin-defined help entries; read them with <see cref="SubcommandRegistry.Metadata{T}"/>.</summary>
    public List<object> Metadata { get; } = new();

    /// <summary>One-line description shown by the built-in help.</summary>
    public string? Description { get; private set; }

    /// <summary>Works as usual, but stays out of the help list (and of the plugin's own command lists).</summary>
    public bool IsHidden { get; private set; }

    /// <summary>Usage line printed on invalid arguments: explicit, else the path.</summary>
    public string Usage => _usage ?? Path;

    public bool HasCustomUsage => _usage != null;

    /// <summary>"/root name" or "/root parent name".</summary>
    public string Path => Parent == null ? $"{Root} {Name}" : $"{Parent.Path} {Name}";

    /// <summary>Index of this command's name in the parsed arguments (0 for "/root x", 1 for "/root parent x").</summary>
    public int Depth => Parent == null ? 0 : Parent.Depth + 1;

    public Subcommand(string root, string name, Action<CommandContext>? handler = null) {
        Root = root;
        Name = name;
        Handler = handler;
    }

    public Subcommand Alias(params string[] aliases) {
        _aliases.AddRange(aliases);
        return this;
    }

    public Subcommand Requires(int args) {
        RequiredArgs = args;
        return this;
    }

    public Subcommand WithUsage(string usage) {
        _usage = usage;
        return this;
    }

    public Subcommand Describe(string description) {
        Description = description;
        return this;
    }

    /// <summary>Keeps the subcommand out of the command lists, e.g. for a feature that is still being tested.</summary>
    public Subcommand Hide() {
        IsHidden = true;
        return this;
    }

    public Subcommand WithMetadata(object metadata) {
        Metadata.Add(metadata);
        return this;
    }

    /// <summary>Nested subcommand, e.g. "/mop plugin update".</summary>
    public Subcommand Sub(string name, Action<CommandContext> handler, Action<Subcommand>? configure = null) {
        var child = new Subcommand(Root, name, handler) { Parent = this };
        configure?.Invoke(child);
        Children[name] = child;
        foreach (var alias in child.Aliases)
            Children[alias] = child;
        return this;
    }

    /// <summary>Distinct children (the dictionary also holds them by alias).</summary>
    public IEnumerable<Subcommand> DistinctChildren => Children.Values.Distinct();
}

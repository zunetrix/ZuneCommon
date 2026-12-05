namespace ZuneCommon.Commands;

/// <summary>
/// A group of subcommands of a plugin's slash command (one file per group, e.g. playback or windows).
/// Register it with <c>services.AddSubcommandGroup&lt;T&gt;()</c>; the plugin's command manager takes every group
/// and calls <see cref="Register"/> on each, in registration order (the order "help" lists them in).
/// </summary>
public interface ISubcommandGroup {
    void Register(SubcommandRegistry registry);
}

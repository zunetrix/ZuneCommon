namespace ZuneCommon.Ipc;

/// <summary>
/// A class whose <see cref="IpcHandleAttribute"/> methods apply the IPC messages of one domain on this client.
/// Register it with <c>services.AddIpcHandler&lt;T&gt;()</c>; once the services are built, the plugin hands every
/// handler to <see cref="IpcBus{TMessage, TType}.RegisterHandlers(System.Collections.Generic.IEnumerable{IIpcHandler})"/>.
/// </summary>
/// <remarks>
/// A handler applies a message locally and never broadcasts it again, so a message cannot loop between clients.
/// Sending stays on the plugin's IPC provider.
/// </remarks>
public interface IIpcHandler;

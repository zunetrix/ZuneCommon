using System;

namespace ZuneCommon.Ipc;

/// <summary>
/// Marks a method <c>void Handler(TMessage message)</c> as the handler of a message type.
/// Registered with <see cref="IpcBus{TMessage, TType}.RegisterHandlers(object)"/>.
/// The parameter is typed <see cref="object"/> so any plugin enum can be used: <c>[IpcHandle(IpcMessageType.Foo)]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IpcHandleAttribute : Attribute {
    public object MessageType { get; }

    public IpcHandleAttribute(object messageType) {
        MessageType = messageType;
    }
}

using System;

namespace ZuneCommon.Ipc;

/// <summary>
/// A message carried by <see cref="IpcBus{TMessage, TType}"/>. The plugin defines the concrete (protobuf) message
/// and the enum of message types; the bus dispatches on <see cref="MessageType"/>.
/// </summary>
public interface IIpcMessage<out TType> where TType : struct, Enum {
    TType MessageType { get; }
}

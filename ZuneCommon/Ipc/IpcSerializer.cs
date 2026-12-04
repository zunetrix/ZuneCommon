using System;
using System.IO;
using System.IO.Compression;

namespace ZuneCommon.Ipc;

/// <summary>Serialization helpers for IPC payloads: protobuf, gzip and raw unmanaged structs.</summary>
public static class IpcSerializer {
    public static byte[] Compress(this byte[] bytes) {
        using var source = new MemoryStream(bytes);
        using var destination = new MemoryStream();
        using (var gzip = new GZipStream(destination, CompressionLevel.Fastest))
            source.CopyTo(gzip);
        return destination.ToArray();
    }

    public static byte[] Decompress(this byte[] bytes) {
        using var source = new MemoryStream(bytes);
        using var destination = new MemoryStream();
        using (var gzip = new GZipStream(source, CompressionMode.Decompress))
            gzip.CopyTo(destination);
        return destination.ToArray();
    }

    public static unsafe byte[] ToBytesUnmanaged<T>(this T value) where T : unmanaged {
        var size = sizeof(T);
        var source = (byte*)&value;
        var bytes = new byte[size];
        fixed (byte* destination = bytes) {
            for (var i = 0; i < size; i++)
                destination[i] = source[i];
        }

        return bytes;
    }

    public static unsafe T ToStructUnmanaged<T>(this byte[] bytes) where T : unmanaged => *bytes.AsPtr<T>();

    public static unsafe T* AsPtr<T>(this byte[] bytes, int offset = 0) where T : unmanaged {
        if (bytes == null) return null;
        fixed (byte* f = bytes) {
            return (T*)(f + offset);
        }
    }

    public static byte[] ProtoSerialize<T>(this T obj) {
        using var memoryStream = new MemoryStream();
        ProtoBuf.Serializer.Serialize(memoryStream, obj);
        return memoryStream.ToArray();
    }

    public static T ProtoDeserialize<T>(this byte[] bytes) => ProtoBuf.Serializer.Deserialize<T>((ReadOnlySpan<byte>)bytes);

    public static T ProtoDeepClone<T>(this T obj) => ProtoBuf.Serializer.DeepClone(obj);
}

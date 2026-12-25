using MessagePack;
using System;
using System.IO;
using System.IO.Pipes;
using System.Net;

namespace MsiGf63Tuner.IPC.IO;

/// <summary>
/// Wraps a <see cref="PipeStream"/> object and reads from it.
/// </summary>
/// <remarks>
/// Deserializes binary data sent by a <see cref="PipeStreamWriter{T}"/>
/// into a .NET CLR object specified by <typeparamref name="T"/>.
/// </remarks>
/// <typeparam name="T">
/// The reference type to deserialize data to.
/// </typeparam>
internal sealed class PipeStreamReader<T> where T : class
{
    /// <summary>
    /// Gets the underlying <see cref="PipeStream"/> object.
    /// </summary>
    internal PipeStream BaseStream { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the pipe is connected or not.
    /// </summary>
    internal bool IsConnected => BaseStream.IsConnected;

    private const int SIZE_INT = sizeof(int);

    /// <summary>
    /// Maximum accepted IPC frame size. Commands are tiny keyed arrays;
    /// one MiB is far above any legitimate message and prevents a malformed
    /// length prefix from triggering a huge allocation.
    /// </summary>
    private const int MaxMessageSize = 1024 * 1024;

    /// <summary>
    /// Constructs a new <see cref="PipeStreamReader{T}"/> object
    /// that reads data from the given <paramref name="stream"/>.
    /// </summary>
    /// <param name="stream">
    /// The pipe stream to read from.
    /// </param>
    internal PipeStreamReader(PipeStream stream)
    {
        BaseStream = stream;
    }

    /// <summary>
    /// Reads the next object from the pipe.
    /// </summary>
    /// <remarks>
    /// This method blocks until an object is
    /// sent or the pipe is disconnected.
    /// </remarks>
    /// <returns>
    /// The next object read from the pipe, or
    /// <c>null</c> if the pipe disconnected.
    /// </returns>
    /// <exception cref="MessagePackSerializationException"/>
    internal T ReadObject()
    {
        int len = ReadLength();
        return len == 0 ? default : ReadObject(len);
    }

    /// <summary>
    /// Reads the length of the next message (in bytes) from the client.
    /// </summary>
    /// <returns>Number of bytes of data the client will be sending.</returns>
    /// <exception cref="InvalidOperationException"/>
    /// <exception cref="IOException"/>
    private int ReadLength()
    {
        byte[] lenbuf = new byte[SIZE_INT];
        int bytesRead = ReadExactly(lenbuf, 0, SIZE_INT);
        if (bytesRead == 0)
        {
            return 0;
        }

        int len = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(lenbuf, 0));
        return len < 0 || len > MaxMessageSize
            ? throw new IOException($"Invalid IPC frame length: {len}.")
            : len;
    }

    /// <exception cref="MessagePackSerializationException"/>
    private T ReadObject(int len)
    {
        byte[] data = new byte[len];
        int bytesRead = ReadExactly(data, 0, data.Length);
        return bytesRead == len
            ? MessagePackSerializer.Deserialize<T>(data, Constants.SerializerOptions)
            : throw new IOException($"Expected {len} bytes, but read {bytesRead}.");
    }

    /// <summary>
    /// Reads exactly <paramref name="count"/> bytes, looping because a single
    /// pipe read may return fewer bytes than requested.
    /// </summary>
    /// <returns>
    /// The number of bytes read. Zero means the pipe disconnected before any
    /// bytes were read; a partial read followed by disconnect throws.
    /// </returns>
    private int ReadExactly(byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int read = BaseStream.Read(buffer, offset + total, count - total);
            if (read == 0)
            {
                if (total == 0)
                {
                    return 0;
                }
                throw new IOException($"Pipe disconnected after {total} of {count} bytes.");
            }
            total += read;
        }
        return total;
    }
}

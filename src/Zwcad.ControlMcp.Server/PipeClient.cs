using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Server;

internal sealed class CadPipeClient
{
    public async Task<CadResponse> SendAsync(
        CadRequest request,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string pipeName)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        using var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(timeoutSource.Token).ConfigureAwait(false);

        await WriteAsync(pipe, request, timeoutSource.Token).ConfigureAwait(false);
        return await ReadAsync<CadResponse>(pipe, timeoutSource.Token).ConfigureAwait(false);
    }

    private static async Task WriteAsync<T>(
        Stream stream,
        T value,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value, IpcJson.Options);
        if (payload.Length > ControlProtocol.MaxMessageBytes)
        {
            throw new InvalidDataException("IPC request is too large.");
        }

        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, 0, header.Length, cancellationToken)
            .ConfigureAwait(false);
        await stream.WriteAsync(payload, 0, payload.Length, cancellationToken)
            .ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> ReadAsync<T>(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var header = await ReadExactlyAsync(stream, sizeof(int), cancellationToken)
            .ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > ControlProtocol.MaxMessageBytes)
        {
            throw new InvalidDataException($"Invalid IPC response length: {length}.");
        }

        var payload = await ReadExactlyAsync(stream, length, cancellationToken)
            .ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload, IpcJson.Options)
               ?? throw new InvalidDataException("ZWCAD returned an empty response.");
    }

    private static async Task<byte[]> ReadExactlyAsync(
        Stream stream,
        int length,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var read = await stream.ReadAsync(
                    buffer,
                    offset,
                    length - offset,
                    cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                throw new EndOfStreamException();
            }

            offset += read;
        }

        return buffer;
    }
}

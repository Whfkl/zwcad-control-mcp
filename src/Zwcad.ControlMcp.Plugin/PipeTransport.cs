using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Plugin;

internal static class PipeTransport
{
    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellationToken)
    {
        var header = await ReadExactlyAsync(stream, sizeof(int), cancellationToken).ConfigureAwait(false);
        var length = BitConverter.ToInt32(header, 0);
        if (length <= 0 || length > ControlProtocol.MaxMessageBytes)
        {
            throw new InvalidDataException($"Invalid IPC message length: {length}.");
        }

        var payload = await ReadExactlyAsync(stream, length, cancellationToken).ConfigureAwait(false);
        return WireJson.Deserialize<T>(Encoding.UTF8.GetString(payload));
    }

    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(WireJson.Serialize(value));
        if (payload.Length > ControlProtocol.MaxMessageBytes)
        {
            throw new InvalidDataException($"IPC message exceeds {ControlProtocol.MaxMessageBytes} bytes.");
        }

        var header = BitConverter.GetBytes(payload.Length);
        await stream.WriteAsync(header, 0, header.Length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, 0, payload.Length, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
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

internal sealed class PipeHost : IDisposable
{
    private readonly Action<CadWorkItem> _enqueue;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
    private Task? _acceptLoop;

    public PipeHost(string pipeName, Action<CadWorkItem> enqueue)
    {
        _pipeName = pipeName;
        _enqueue = enqueue;
    }

    public void Start()
    {
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_shutdown.Token));
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        try
        {
            _acceptLoop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // ZWCAD is shutting down; cancellation is expected.
        }

        _shutdown.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var security = new PipeSecurity();
            var identity = WindowsIdentity.GetCurrent().User
                           ?? throw new InvalidOperationException(
                               "Cannot determine the current Windows user.");
            security.AddAccessRule(new PipeAccessRule(
                identity,
                PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
                AccessControlType.Allow));

            var pipe = new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                0,
                0,
                security);

            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                _ = HandleConnectionAsync(pipe, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                pipe.Dispose();
                break;
            }
            catch
            {
                pipe.Dispose();
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleConnectionAsync(
        NamedPipeServerStream pipe,
        CancellationToken cancellationToken)
    {
        using (pipe)
        {
            CadRequest? request = null;
            try
            {
                request = await PipeTransport.ReadAsync<CadRequest>(pipe, cancellationToken)
                    .ConfigureAwait(false);

                if (request.ProtocolVersion != ControlProtocol.Version)
                {
                    throw new InvalidDataException(
                        $"Unsupported protocol version {request.ProtocolVersion}.");
                }

                var workItem = new CadWorkItem(request);
                _enqueue(workItem);
                var response = await workItem.Completion.Task.ConfigureAwait(false);
                await PipeTransport.WriteAsync(pipe, response, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                if (pipe.IsConnected)
                {
                    var response = new CadResponse
                    {
                        RequestId = request?.RequestId ?? string.Empty,
                        Status = "failed",
                        Message = exception.Message
                    };

                    try
                    {
                        await PipeTransport.WriteAsync(pipe, response, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    catch
                    {
                        // Client disconnected.
                    }
                }
            }
        }
    }
}

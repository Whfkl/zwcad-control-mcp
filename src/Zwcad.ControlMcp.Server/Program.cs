using System.Text;
using Zwcad.ControlMcp.Server;

Console.InputEncoding = new UTF8Encoding(false);
Console.OutputEncoding = new UTF8Encoding(false);

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

var server = new McpServer(Console.In, Console.Out);
await server.RunAsync(shutdown.Token);

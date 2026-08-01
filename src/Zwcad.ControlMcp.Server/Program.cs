using System.Text;
using Zwcad.ControlMcp.Contracts;
using Zwcad.ControlMcp.Server;

Console.InputEncoding = new UTF8Encoding(false);
Console.OutputEncoding = new UTF8Encoding(false);

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

var dataDirectory = ControlStorage.GetDataDirectory(AppDomain.CurrentDomain.BaseDirectory);
ControlStorage.EnsureDirectories(dataDirectory);
var server = new McpServer(Console.In, Console.Out, dataDirectory);
await server.RunAsync(shutdown.Token);

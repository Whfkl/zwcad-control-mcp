using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Zwcad.ControlMcp.Contracts;
using ZwSoft.ZwCAD.Runtime;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(Zwcad.ControlMcp.Plugin.PluginEntry))]
[assembly: CommandClass(typeof(Zwcad.ControlMcp.Plugin.PluginEntry))]

namespace Zwcad.ControlMcp.Plugin;

public sealed class PluginEntry : IExtensionApplication
{
    private readonly ConcurrentQueue<CadWorkItem> _queue =
        new ConcurrentQueue<CadWorkItem>();
    private readonly CadExecutionEngine _executionEngine = new CadExecutionEngine();
    private PipeHost? _pipeHost;
    private int _dispatchPending;
    private bool _terminated;

    public void Initialize()
    {
        _pipeHost = new PipeHost(Enqueue);
        _pipeHost.Start();
        CadApplication.Idle += OnApplicationIdle;

        var editor = CadApplication.DocumentManager.MdiActiveDocument?.Editor;
        editor?.WriteMessage(
            "\n[ZWCAD Control MCP] 插件已启动，正在后台监听本地 MCP 请求。");
    }

    public void Terminate()
    {
        _terminated = true;
        CadApplication.Idle -= OnApplicationIdle;
        _pipeHost?.Dispose();
        _pipeHost = null;

        while (_queue.TryDequeue(out var item))
        {
            item.Completion.TrySetResult(new CadResponse
            {
                RequestId = item.Request.RequestId,
                Status = "cad_unavailable",
                Message = "ZWCAD is shutting down."
            });
        }
    }

    [CommandMethod("ZWMCPSTATUS", CommandFlags.Session)]
    public void ShowStatus()
    {
        var editor = CadApplication.DocumentManager.MdiActiveDocument?.Editor;
        editor?.WriteMessage(
            $"\n[ZWCAD Control MCP] 监听状态：{(_terminated ? "已停止" : "运行中")}，等待请求：{_queue.Count}。");
    }

    private void Enqueue(CadWorkItem workItem)
    {
        if (_terminated)
        {
            workItem.Completion.TrySetResult(new CadResponse
            {
                RequestId = workItem.Request.RequestId,
                Status = "cad_unavailable",
                Message = "ZWCAD Control MCP plugin is not running."
            });
            return;
        }

        _queue.Enqueue(workItem);
    }

    private void OnApplicationIdle(object? sender, EventArgs eventArgs)
    {
        if (_terminated ||
            Interlocked.CompareExchange(ref _dispatchPending, 1, 0) != 0)
        {
            return;
        }

        if (!_queue.TryDequeue(out var workItem))
        {
            Interlocked.Exchange(ref _dispatchPending, 0);
            return;
        }

        try
        {
            CadApplication.DocumentManager.ExecuteInCommandContextAsync(
                _ => ExecuteInCommandContextAsync(workItem),
                null);
        }
        catch (System.Exception exception)
        {
            workItem.Completion.TrySetResult(new CadResponse
            {
                RequestId = workItem.Request.RequestId,
                Status = "runtime_error",
                Message = exception.ToString()
            });
            Interlocked.Exchange(ref _dispatchPending, 0);
        }
    }

    private Task ExecuteInCommandContextAsync(CadWorkItem workItem)
    {
        try
        {
            var response = _executionEngine.Execute(workItem.Request);
            workItem.Completion.TrySetResult(response);
        }
        catch (System.Exception exception)
        {
            workItem.Completion.TrySetResult(new CadResponse
            {
                RequestId = workItem.Request.RequestId,
                Status = "runtime_error",
                Message = exception.ToString()
            });
        }
        finally
        {
            Interlocked.Exchange(ref _dispatchPending, 0);
        }

        return Task.FromResult(0);
    }
}

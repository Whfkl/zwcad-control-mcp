using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Zwcad.ControlMcp.Contracts;
using ZwSoft.ZwCAD.Runtime;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(Zwcad.ControlMcp.Plugin.PluginEntry))]
[assembly: CommandClass(typeof(Zwcad.ControlMcp.Plugin.PluginEntry))]

namespace Zwcad.ControlMcp.Plugin;

public sealed class PluginEntry : IExtensionApplication
{
    private static PluginEntry? _current;
    private readonly ConcurrentQueue<CadWorkItem> _queue =
        new ConcurrentQueue<CadWorkItem>();
    private CadExecutionEngine? _executionEngine;
    private InstanceRegistrationHost? _instanceRegistration;
    private PipeHost? _pipeHost;
    private Control? _uiDispatcher;
    private int _dispatchPending;
    private bool _terminated;

    public void Initialize()
    {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveLoadedAssembly;
        _current = this;
        _instanceRegistration = new InstanceRegistrationHost();
        _executionEngine = new CadExecutionEngine(_instanceRegistration.InstanceId);
        _uiDispatcher = new Control();
        _uiDispatcher.CreateControl();
        _pipeHost = new PipeHost(_instanceRegistration.PipeName, Enqueue);
        _pipeHost.Start();
        PluginLog.Write("Plugin initialized; named-pipe listener is starting.");

        var editor = CadApplication.DocumentManager.MdiActiveDocument?.Editor;
        editor?.WriteMessage(
            "\n[ZWCAD Control MCP] 插件已启动，正在后台监听本地 MCP 请求。");
    }

    public void Terminate()
    {
        _terminated = true;
        AppDomain.CurrentDomain.AssemblyResolve -= ResolveLoadedAssembly;
        _pipeHost?.Dispose();
        _pipeHost = null;
        _instanceRegistration?.Dispose();
        _instanceRegistration = null;
        _executionEngine = null;
        _uiDispatcher?.Dispose();
        _uiDispatcher = null;
        _current = null;
        PluginLog.Write("Plugin terminated.");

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

    private static Assembly? ResolveLoadedAssembly(
        object sender,
        ResolveEventArgs arguments)
    {
        var requestedName = new AssemblyName(arguments.Name).Name;
        if (string.IsNullOrWhiteSpace(requestedName))
        {
            return null;
        }

        return AppDomain.CurrentDomain
            .GetAssemblies()
            .FirstOrDefault(assembly =>
                string.Equals(
                    assembly.GetName().Name,
                    requestedName,
                    StringComparison.OrdinalIgnoreCase));
    }

    [CommandMethod("ZWMCPSTATUS", CommandFlags.Session)]
    public static void ShowStatus()
    {
        var current = _current;
        var editor = CadApplication.DocumentManager.MdiActiveDocument?.Editor;
        editor?.WriteMessage(
            $"\n[ZWCAD Control MCP] 监听状态：{(current == null || current._terminated ? "已停止" : "运行中")}，等待请求：{current?._queue.Count ?? 0}。");
    }

    [CommandMethod(
        "ZWMCPDISPATCH",
        CommandFlags.NoHistory | CommandFlags.UsePickSet)]
    public static void DispatchQueuedRequest()
    {
        _current?.ExecuteNextInCommandContext();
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
        PluginLog.Write(
            $"Request {workItem.Request.RequestId} enqueued: {workItem.Request.Operation}.");
        PostDispatchRequest();
    }

    private void PostDispatchRequest()
    {
        var dispatcher = _uiDispatcher;
        if (_terminated || dispatcher == null || dispatcher.IsDisposed)
        {
            return;
        }

        try
        {
            dispatcher.BeginInvoke((Action)QueueCadCommand);
        }
        catch (System.Exception exception)
        {
            PluginLog.Write("Failed to post to the ZWCAD UI thread: " + exception);
        }
    }

    private void QueueCadCommand()
    {
        if (_terminated ||
            Interlocked.CompareExchange(ref _dispatchPending, 1, 0) != 0)
        {
            return;
        }

        if (_queue.IsEmpty)
        {
            Interlocked.Exchange(ref _dispatchPending, 0);
            return;
        }

        var document = CadApplication.DocumentManager.MdiActiveDocument;
        if (document == null)
        {
            FailNext("ZWCAD has no active document.");
            return;
        }

        try
        {
            PluginLog.Write("Queueing ZWMCPDISPATCH in the ZWCAD command stream.");
            document.SendStringToExecute(
                "ZWMCPDISPATCH ",
                false,
                false,
                false);
        }
        catch (System.Exception exception)
        {
            PluginLog.Write("Failed to queue ZWMCPDISPATCH: " + exception);
            FailNext(exception.ToString());
        }
    }

    private void ExecuteNextInCommandContext()
    {
        if (!_queue.TryDequeue(out var workItem))
        {
            Interlocked.Exchange(ref _dispatchPending, 0);
            return;
        }

        PluginLog.Write(
            $"Executing request {workItem.Request.RequestId}: {workItem.Request.Operation}.");
        try
        {
            var response = _executionEngine?.Execute(workItem.Request)
                           ?? new CadResponse
                           {
                               RequestId = workItem.Request.RequestId,
                               Status = "cad_unavailable",
                               Message = "ZWCAD Control MCP is not initialized."
                           };
            workItem.Completion.TrySetResult(response);
            PluginLog.Write(
                $"Request {workItem.Request.RequestId} completed with {response.Status}.");
        }
        catch (System.Exception exception)
        {
            workItem.Completion.TrySetResult(new CadResponse
            {
                RequestId = workItem.Request.RequestId,
                Status = "runtime_error",
                Message = exception.ToString()
            });
            PluginLog.Write(
                $"Request {workItem.Request.RequestId} failed: {exception}");
        }
        finally
        {
            Interlocked.Exchange(ref _dispatchPending, 0);
            if (!_queue.IsEmpty)
            {
                PostDispatchRequest();
            }
        }
    }

    private void FailNext(string message)
    {
        if (_queue.TryDequeue(out var workItem))
        {
            workItem.Completion.TrySetResult(new CadResponse
            {
                RequestId = workItem.Request.RequestId,
                Status = "cad_unavailable",
                Message = message
            });
        }

        Interlocked.Exchange(ref _dispatchPending, 0);
        if (!_queue.IsEmpty)
        {
            PostDispatchRequest();
        }
    }
}

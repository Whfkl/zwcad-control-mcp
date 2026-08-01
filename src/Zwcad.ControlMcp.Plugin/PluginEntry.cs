using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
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
    private int _dispatchPending;
    private bool _terminated;

    public void Initialize()
    {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveLoadedAssembly;
        _current = this;
        var pluginDirectory = Path.GetDirectoryName(
            typeof(PluginEntry).Assembly.Location)
            ?? AppDomain.CurrentDomain.BaseDirectory;
        var dataDirectory = ControlStorage.GetDataDirectory(pluginDirectory);
        ControlStorage.EnsureDirectories(dataDirectory);
        PluginLog.Initialize(dataDirectory);
        _instanceRegistration = new InstanceRegistrationHost(dataDirectory);
        _executionEngine = new CadExecutionEngine(
            _instanceRegistration.InstanceId,
            dataDirectory);
        CadApplication.Idle += OnCadIdle;
        _pipeHost = new PipeHost(_instanceRegistration.PipeName, Enqueue);
        _pipeHost.Start();
        PluginLog.Write("Plugin initialized; named-pipe listener is starting.");

        var editor = CadApplication.DocumentManager.MdiActiveDocument?.Editor;
        editor?.WriteMessage(
            "\n[ZWCAD Control MCP] 插件已启动，正在后台监听本地 MCP 请求。" +
            $"\n[ZWCAD Control MCP] 本地数据目录：{dataDirectory}" +
            "\n[ZWCAD Control MCP] captures 和 logs\\plugin.log 可按需清理；" +
            "清理 selections 会删除保存的 selection_ref；" +
            "instances 仅应在所有 ZWCAD 进程关闭后清理。");
    }

    public void Terminate()
    {
        _terminated = true;
        AppDomain.CurrentDomain.AssemblyResolve -= ResolveLoadedAssembly;
        CadApplication.Idle -= OnCadIdle;
        _pipeHost?.Dispose();
        _pipeHost = null;
        _instanceRegistration?.Dispose();
        _instanceRegistration = null;
        _executionEngine = null;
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
    }

    private void OnCadIdle(object sender, EventArgs eventArgs)
    {
        if (_terminated || _queue.IsEmpty)
        {
            return;
        }

        try
        {
            QueueCadCommand();
        }
        catch (System.Exception exception)
        {
            PluginLog.Write("Failed to dispatch from ZWCAD Idle: " + exception);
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
                "ZWMCPDISPATCH\n",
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
    }
}

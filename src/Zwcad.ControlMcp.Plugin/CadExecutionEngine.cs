using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using Zwcad.ControlMcp.Contracts;
using ZwSoft.ZwCAD.DatabaseServices;
using ZwSoft.ZwCAD.Runtime;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class CadExecutionEngine
{
    private readonly SelectionInspector _selectionInspector = new SelectionInspector();

    public CadResponse Execute(CadRequest request)
    {
        var stopwatch = Stopwatch.StartNew();
        var document = CadApplication.DocumentManager.MdiActiveDocument;
        if (document == null)
        {
            return Failure(request, "cad_unavailable", "ZWCAD has no active document.", stopwatch);
        }

        try
        {
            CadResponse response;
            switch (request.Operation)
            {
                case "run_csharp":
                    response = RunCSharp(request, document);
                    break;
                case "run_lisp":
                    response = RunLisp(request);
                    break;
                case "inspect_selection":
                    response = _selectionInspector.Inspect(request, document);
                    break;
                case "get_runtime_info":
                    response = new CadResponse
                    {
                        RequestId = request.RequestId,
                        Status = "completed"
                    };
                    break;
                default:
                    response = Failure(
                        request,
                        "failed",
                        $"Unknown operation '{request.Operation}'.",
                        stopwatch);
                    break;
            }

            response.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
            response.Document = document.Name;
            response.CadVersion = typeof(CadApplication).Assembly.GetName().Version?.ToString();
            response.CadInstallDirectory = System.IO.Path.GetDirectoryName(
                typeof(CadApplication).Assembly.Location);
            return response;
        }
        catch (System.Exception exception)
        {
            return Failure(request, "runtime_error", exception.ToString(), stopwatch, document.Name);
        }
    }

    private static CadResponse RunCSharp(
        CadRequest request,
        ZwSoft.ZwCAD.ApplicationServices.Document document)
    {
        if (string.IsNullOrWhiteSpace(request.AssemblyBase64))
        {
            throw new InvalidOperationException("The compiled C# assembly is missing.");
        }

        var assemblyBytes = Convert.FromBase64String(request.AssemblyBase64);
        var symbolsBytes = string.IsNullOrWhiteSpace(request.SymbolsBase64)
            ? null
            : Convert.FromBase64String(request.SymbolsBase64);
        var assembly = symbolsBytes == null
            ? Assembly.Load(assemblyBytes)
            : Assembly.Load(assemblyBytes, symbolsBytes);

        const string generatedTypeName =
            "Zwcad.ControlMcp.Generated.SubmittedScript";
        var scriptType = assembly.GetType(
            generatedTypeName,
            throwOnError: false,
            ignoreCase: false);
        if (scriptType == null)
        {
            throw new InvalidOperationException(
                $"Compiled assembly does not contain '{generatedTypeName}'.");
        }

        if (scriptType.IsAbstract ||
            !typeof(IZwcadScript).IsAssignableFrom(scriptType))
        {
            throw new InvalidOperationException(
                $"'{generatedTypeName}' does not implement IZwcadScript.");
        }

        var script = (IZwcadScript)Activator.CreateInstance(scriptType);
        var output = new List<string>();
        var context = new ZwcadScriptContext(document, CancellationToken.None, output);
        var value = script.Execute(context);

        return new CadResponse
        {
            RequestId = request.RequestId,
            Status = "completed",
            ResultJson = ValueSnapshot.Serialize(value),
            Output = output
        };
    }

    private static CadResponse RunLisp(CadRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            throw new InvalidOperationException("LISP code is empty.");
        }

        var wrappedCode = "(progn " + request.Code + "\n)";
        var status = ZcedEvaluateLisp(wrappedCode, out var resultPointer);
        // ZWCAD 2026 returns 5000 after evaluating the expression, while
        // ObjectARX-compatible hosts commonly return RTNORM (5100).
        if (status != 5000 && status != 5100)
        {
            throw new InvalidOperationException(
                $"zcedEvaluateLisp failed with status {status}.");
        }

        var snapshot = new LispResultSnapshot();
        if (resultPointer != IntPtr.Zero)
        {
            using var result = ResultBuffer.Create(resultPointer, true);
            foreach (var item in result.AsArray())
            {
                snapshot.Values.Add(new LispValueSnapshot
                {
                    TypeCode = item.TypeCode,
                    Type = ((LispDataType)item.TypeCode).ToString(),
                    Value = ValueSnapshot.ToInvariantString(item.Value)
                });
            }
        }

        return new CadResponse
        {
            RequestId = request.RequestId,
            Status = "completed",
            ResultJson = WireJson.Serialize(snapshot)
        };
    }

    [DllImport(
        "ZWCAD.exe",
        EntryPoint = "zcedEvaluateLisp",
        CharSet = CharSet.Unicode,
        CallingConvention = CallingConvention.Cdecl)]
    private static extern int ZcedEvaluateLisp(
        [MarshalAs(UnmanagedType.LPWStr)] string expression,
        out IntPtr result);

    private static CadResponse Failure(
        CadRequest request,
        string status,
        string message,
        Stopwatch stopwatch,
        string? document = null) =>
        new CadResponse
        {
            RequestId = request.RequestId,
            Status = status,
            Message = message,
            ElapsedMilliseconds = stopwatch.ElapsedMilliseconds,
            Document = document
        };
}

[DataContract]
internal sealed class LispResultSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "lisp_result";

    [DataMember(Name = "values", Order = 2)]
    public List<LispValueSnapshot> Values { get; set; } = new List<LispValueSnapshot>();
}

[DataContract]
internal sealed class LispValueSnapshot
{
    [DataMember(Name = "type_code", Order = 1)]
    public int TypeCode { get; set; }

    [DataMember(Name = "type", Order = 2)]
    public string Type { get; set; } = string.Empty;

    [DataMember(Name = "value", Order = 3)]
    public string? Value { get; set; }
}

internal static class ValueSnapshot
{
    public static string Serialize(object? value)
    {
        var snapshot = new RuntimeValueSnapshot
        {
            Type = value?.GetType().FullName ?? "null",
            Value = ToInvariantString(value)
        };
        return WireJson.Serialize(snapshot);
    }

    public static string? ToInvariantString(object? value)
    {
        switch (value)
        {
            case null:
                return null;
            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            default:
                return value.ToString();
        }
    }
}

[DataContract]
internal sealed class RuntimeValueSnapshot
{
    [DataMember(Name = "kind", Order = 1)]
    public string Kind { get; set; } = "runtime_value";

    [DataMember(Name = "type", Order = 2)]
    public string Type { get; set; } = string.Empty;

    [DataMember(Name = "value", Order = 3, EmitDefaultValue = false)]
    public string? Value { get; set; }
}

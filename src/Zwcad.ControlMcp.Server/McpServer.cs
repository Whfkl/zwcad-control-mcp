using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Server;

internal sealed class McpServer
{
    private static readonly string[] SupportedProtocolVersions =
    {
        "2025-11-25",
        "2025-06-18",
        "2025-03-26",
        "2024-11-05"
    };
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly CadPipeClient _pipeClient = new();
    private readonly RoslynCompiler _compiler = new();
    private readonly ZwcadInstanceRegistry _instanceRegistry;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public McpServer(TextReader input, TextWriter output, string dataDirectory)
    {
        _input = input;
        _output = output;
        _instanceRegistry = new ZwcadInstanceRegistry(dataDirectory);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var pending = new List<Task>();
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await _input.ReadLineAsync().ConfigureAwait(false);
            if (line == null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            pending.RemoveAll(task => task.IsCompleted);
            pending.Add(ProcessLineAsync(line, cancellationToken));
        }

        if (pending.Count != 0)
        {
            await Task.WhenAll(pending).ConfigureAwait(false);
        }
    }

    private async Task ProcessLineAsync(string line, CancellationToken cancellationToken)
    {
        JsonElement? id = null;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.TryGetProperty("id", out var idElement))
            {
                id = idElement.Clone();
            }

            var method = root.GetProperty("method").GetString() ?? string.Empty;
            if (id == null)
            {
                return;
            }

            object result = method switch
            {
                "initialize" => HandleInitialize(root),
                "ping" => new { },
                "tools/list" => new { tools = ToolDefinitions.All },
                "tools/call" => await HandleToolCallAsync(root, cancellationToken)
                    .ConfigureAwait(false),
                _ => throw new McpException(-32601, $"Method not found: {method}")
            };
            await WriteResultAsync(id.Value, result, cancellationToken).ConfigureAwait(false);
        }
        catch (McpException exception)
        {
            if (id.HasValue)
            {
                await WriteErrorAsync(
                        id.Value,
                        exception.Code,
                        exception.Message,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            if (id.HasValue)
            {
                await WriteErrorAsync(id.Value, -32603, exception.Message, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    private static object HandleInitialize(JsonElement root)
    {
        var requested = root
            .GetProperty("params")
            .GetProperty("protocolVersion")
            .GetString();
        var protocolVersion = requested != null &&
                              SupportedProtocolVersions.Contains(requested)
            ? requested
            : SupportedProtocolVersions[0];
        return new
        {
            protocolVersion,
            capabilities = new
            {
                tools = new { listChanged = false }
            },
            serverInfo = new
            {
                name = "zwcad-control-mcp",
                title = "ZWCAD Control MCP",
                version = "0.3.0",
                description = "Interactive ZWCAD control through C#, LISP, and multimodal selection inspection."
            }
        };
    }

    private async Task<object> HandleToolCallAsync(
        JsonElement root,
        CancellationToken cancellationToken)
    {
        var parameters = root.GetProperty("params");
        var name = parameters.GetProperty("name").GetString()
                   ?? throw new McpException(-32602, "Tool name is required.");
        var arguments = parameters.TryGetProperty("arguments", out var argumentElement)
            ? argumentElement
            : default;

        if (name == "list_zwcad_instances")
        {
            var instances = _instanceRegistry.ListLive();
            return ToolSuccess(
                $"Found {instances.Count} running ZWCAD instance(s).",
                new
                {
                    kind = "zwcad_instance_list",
                    instances = instances.Select(item => new
                    {
                        instance_id = item.InstanceId,
                        process_id = item.ProcessId,
                        cad_version = item.CadVersion,
                        cad_install_directory = item.CadInstallDirectory,
                        registered_at_utc = item.RegisteredAtUtc
                    })
                });
        }

        var liveInstances = _instanceRegistry.ListLive();
        var requestedInstanceId = OptionalString(arguments, "instance_id");
        var instance = ResolveInstance(liveInstances, requestedInstanceId);
        var request = new CadRequest
        {
            RequestId = Guid.NewGuid().ToString("N"),
            InstanceId = instance.InstanceId,
            DocumentId = OptionalString(arguments, "document_id"),
            SelectionId = OptionalString(arguments, "selection_id"),
            SelectionLabel = OptionalString(arguments, "selection_label")
        };
        var timeout = TimeSpan.FromSeconds(30);

        try
        {
            CadResponse? runtime = null;
            var requiresActiveDocument =
                name is "run_Csharp" or "run_lisp" or
                "inspect_selection" or "get_selection_context";
            if (requiresActiveDocument)
            {
                runtime = await _pipeClient.SendAsync(
                        new CadRequest
                        {
                            RequestId = Guid.NewGuid().ToString("N"),
                            Operation = "get_runtime_info",
                            InstanceId = instance.InstanceId,
                            DocumentId = request.DocumentId
                        },
                        TimeSpan.FromSeconds(10),
                        cancellationToken,
                        instance.PipeName)
                    .ConfigureAwait(false);
                if (runtime.Status != "completed")
                {
                    return ToolError(
                        "Cannot resolve the target ZWCAD document.",
                        new
                        {
                            status = runtime.Status,
                            message = runtime.Message,
                            instance_id = instance.InstanceId,
                            document_id = request.DocumentId
                        });
                }

                request.DocumentId ??= runtime.DocumentId;
            }

            switch (name)
            {
                case "list_documents":
                    request.Operation = "list_documents";
                    break;
                case "list_selection_contexts":
                    request.Operation = "list_selection_contexts";
                    break;
                case "get_selection_context":
                    request.Operation = "get_selection_context";
                    request.IncludePdf =
                        OptionalBoolean(arguments, "include_pdf", false);
                    request.IncludePng =
                        OptionalBoolean(arguments, "include_png", false);
                    timeout = TimeSpan.FromSeconds(120);
                    request.IncludeGeometry =
                        OptionalBoolean(arguments, "include_geometry", true);
                    request.IncludeProperties =
                        OptionalBoolean(arguments, "include_properties", true);
                    request.MaxEntities = Clamp(
                        OptionalInteger(arguments, "max_entities", 500),
                        1,
                        5000);
                    break;
                case "run_Csharp":
                {
                    var code = RequiredString(arguments, "code");
                    if (runtime == null ||
                        string.IsNullOrWhiteSpace(runtime.CadInstallDirectory))
                    {
                        return ToolError(
                            "Cannot determine the active ZWCAD runtime.",
                            new { status = "cad_unavailable" });
                    }

                    var compilation = _compiler.Compile(
                        code,
                        runtime.CadInstallDirectory);
                    if (!compilation.Success)
                    {
                        return ToolError(
                            "C# compilation failed.",
                            new
                            {
                                status = "compile_error",
                                diagnostics = compilation.Diagnostics
                            });
                    }

                    request.Operation = "run_csharp";
                    request.Code = code;
                    request.AssemblyBase64 =
                        Convert.ToBase64String(compilation.Assembly!);
                    timeout = ReadTimeout(arguments, "timeout_ms", 30_000);
                    break;
                }
                case "run_lisp":
                    request.Operation = "run_lisp";
                    request.Code = RequiredString(arguments, "code");
                    timeout = ReadTimeout(arguments, "timeout_ms", 30_000);
                    break;
                case "inspect_selection":
                    request.Operation = "inspect_selection";
                    request.Prompt = OptionalString(arguments, "prompt")
                                     ?? "请选择需要 AI 理解的区域或实体";
                    request.SelectionMode =
                        OptionalString(arguments, "selection_mode")
                        ?? "user_choice";
                    request.IncludePdf =
                        OptionalBoolean(arguments, "include_pdf", false);
                    request.IncludePng =
                        OptionalBoolean(arguments, "include_png", false);
                    request.IncludeGeometry =
                        OptionalBoolean(arguments, "include_geometry", true);
                    request.IncludeProperties =
                        OptionalBoolean(arguments, "include_properties", true);
                    request.MaxEntities = Clamp(
                        OptionalInteger(arguments, "max_entities", 500),
                        1,
                        5000);
                    var interactionTimeout = ReadTimeoutMilliseconds(
                        arguments,
                        "user_interaction_timeout_ms",
                        600_000);
                    request.InteractionTimeoutMs = interactionTimeout;
                    timeout =
                        TimeSpan.FromMilliseconds(interactionTimeout + 5_000L);
                    break;
                default:
                    throw new McpException(-32602, $"Unknown tool: {name}");
            }

            var response = await _pipeClient
                .SendAsync(
                    request,
                    timeout,
                    cancellationToken,
                    instance.PipeName)
                .ConfigureAwait(false);
            SelectionImageCapture? image = null;
            string? imageError = null;
            if (request.IncludePng && response.Status == "completed")
            {
                if (string.IsNullOrWhiteSpace(response.FilePath))
                {
                    imageError =
                        "ZWCAD did not provide a native PDF for PNG rendering.";
                }
                else
                {
                    try
                    {
                        image = SelectionImageRenderer.Render(response.FilePath!);
                    }
                    catch (Exception exception)
                    {
                        imageError = exception.Message;
                    }
                }
            }

            return ToToolResult(
                response,
                request.IncludePdf,
                image,
                imageError);
        }
        catch (TimeoutException)
        {
            return ToolError(
                "Timed out while connecting to the ZWCAD plugin.",
                new { status = "cad_unavailable" });
        }
        catch (OperationCanceledException)
        {
            return ToolError(
                "The ZWCAD operation timed out or was cancelled.",
                new { status = "timeout" });
        }
        catch (IOException exception)
        {
            return ToolError(
                "Cannot communicate with ZWCAD. Load Zwcad.ControlMcp.Plugin.dll with NETLOAD.",
                new { status = "cad_unavailable", detail = exception.Message });
        }
    }

    internal static object ToToolResult(
        CadResponse response,
        bool includePdf = true,
        SelectionImageCapture? image = null,
        string? imageError = null)
    {
        var content = new List<object>
        {
            new
            {
                type = "text",
                text = response.Message ??
                       $"ZWCAD operation finished with status {response.Status}."
            }
        };
        if (image != null)
        {
            content.Add(new
            {
                type = "text",
                text =
                    $"ZWCAD native-plot selection PNG: " +
                    $"{Path.GetFileName(image.Path)} " +
                    $"({image.Width}x{image.Height}, {image.Dpi} DPI)"
            });
            content.Add(new
            {
                type = "image",
                data = Convert.ToBase64String(image.Bytes),
                mimeType = "image/png"
            });
        }
        else if (!string.IsNullOrWhiteSpace(imageError))
        {
            content.Add(new
            {
                type = "text",
                text = "PNG rendering failed: " + imageError
            });
        }

        if (includePdf &&
            !string.IsNullOrWhiteSpace(response.FilePath) &&
            File.Exists(response.FilePath))
        {
            var fileBytes = File.ReadAllBytes(response.FilePath);
            content.Add(new
            {
                type = "text",
                text = $"ZWCAD native selection PDF: {response.FileName}"
            });
            content.Add(new
            {
                type = "resource",
                resource = new
                {
                    uri = "zwcad-control://capture/" +
                          Uri.EscapeDataString(
                              response.FileName ?? "selection.pdf"),
                    mimeType = response.FileMimeType ?? "application/pdf",
                    blob = Convert.ToBase64String(fileBytes)
                }
            });
        }

        JsonElement structured;
        if (!string.IsNullOrWhiteSpace(response.ResultJson))
        {
            var node = JsonNode.Parse(response.ResultJson!);
            if (node is JsonObject resultObject)
            {
                if (image != null)
                {
                    resultObject["png_generated"] = true;
                    resultObject["png_path"] = image.Path;
                    resultObject["png_bytes"] = image.Bytes.Length;
                    resultObject["png_width"] = image.Width;
                    resultObject["png_height"] = image.Height;
                    resultObject["png_dpi"] = image.Dpi;
                }
                else if (!string.IsNullOrWhiteSpace(imageError))
                {
                    resultObject["png_generated"] = false;
                    resultObject["png_error"] = imageError;
                }
            }

            structured = JsonSerializer.SerializeToElement(
                node,
                ServerJson.Options);
        }
        else
        {
            structured = JsonSerializer.SerializeToElement(
                new
                {
                    status = response.Status,
                    message = response.Message,
                    elapsed_ms = response.ElapsedMilliseconds,
                    document = response.Document,
                    output = response.Output
                },
                ServerJson.Options);
        }

        return new
        {
            content,
            structuredContent = structured,
            isError = response.Status != "completed"
        };
    }

    private static object ToolError(string message, object structuredContent) =>
        new
        {
            content = new[] { new { type = "text", text = message } },
            structuredContent,
            isError = true
        };

    private static object ToolSuccess(string message, object structuredContent) =>
        new
        {
            content = new[] { new { type = "text", text = message } },
            structuredContent,
            isError = false
        };

    private static InstanceRegistration ResolveInstance(
        IReadOnlyList<InstanceRegistration> instances,
        string? requestedInstanceId)
    {
        if (!string.IsNullOrWhiteSpace(requestedInstanceId))
        {
            return instances.FirstOrDefault(item =>
                       string.Equals(
                           item.InstanceId,
                           requestedInstanceId,
                           StringComparison.OrdinalIgnoreCase))
                   ?? throw new McpException(
                       -32602,
                       $"ZWCAD instance '{requestedInstanceId}' is not available.");
        }

        return instances.Count switch
        {
            1 => instances[0],
            0 => throw new McpException(
                -32602,
                "No running ZWCAD instance has registered the control plugin."),
            _ => throw new McpException(
                -32602,
                "Multiple ZWCAD instances are available; call list_zwcad_instances " +
                "and provide instance_id.")
        };
    }

    private async Task WriteResultAsync(
        JsonElement id,
        object result,
        CancellationToken cancellationToken)
    {
        await WriteAsync(new { jsonrpc = "2.0", id, result }, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task WriteErrorAsync(
        JsonElement id,
        int code,
        string message,
        CancellationToken cancellationToken)
    {
        await WriteAsync(
                new { jsonrpc = "2.0", id, error = new { code, message } },
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task WriteAsync(object value, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(value, ServerJson.Options);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _output.WriteLineAsync(json).ConfigureAwait(false);
            await _output.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private static string RequiredString(JsonElement arguments, string property)
    {
        var value = OptionalString(arguments, property);
        return string.IsNullOrWhiteSpace(value)
            ? throw new McpException(-32602, $"'{property}' is required.")
            : value!;
    }

    private static string? OptionalString(JsonElement arguments, string property) =>
        arguments.ValueKind == JsonValueKind.Object &&
        arguments.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool OptionalBoolean(
        JsonElement arguments,
        string property,
        bool defaultValue) =>
        arguments.ValueKind == JsonValueKind.Object &&
        arguments.TryGetProperty(property, out var value) &&
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : defaultValue;

    private static int OptionalInteger(
        JsonElement arguments,
        string property,
        int defaultValue) =>
        arguments.ValueKind == JsonValueKind.Object &&
        arguments.TryGetProperty(property, out var value) &&
        value.TryGetInt32(out var result)
            ? result
            : defaultValue;

    private static TimeSpan ReadTimeout(
        JsonElement arguments,
        string property,
        int defaultMilliseconds)
    {
        return TimeSpan.FromMilliseconds(
            ReadTimeoutMilliseconds(arguments, property, defaultMilliseconds));
    }

    private static int ReadTimeoutMilliseconds(
        JsonElement arguments,
        string property,
        int defaultMilliseconds) =>
        Clamp(
            OptionalInteger(arguments, property, defaultMilliseconds),
            1_000,
            900_000);

    private static int Clamp(int value, int minimum, int maximum) =>
        value < minimum ? minimum : value > maximum ? maximum : value;
}

internal sealed class McpException : Exception
{
    public McpException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    public int Code { get; }
}

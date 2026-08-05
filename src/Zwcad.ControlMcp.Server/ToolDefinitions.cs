namespace Zwcad.ControlMcp.Server;

internal static class ToolDefinitions
{
    public static object[] All { get; } =
    {
        new
        {
            name = "get_zwcad_context",
            title = "Get ZWCAD contexts",
            description = "List all currently available ZWCAD instance and document contexts. If multiple contexts are returned, ask the user to identify the target document before subsequent tool calls in ZWCAD.",
            inputSchema = EmptyInput(),
            outputSchema = new
            {
                type = "object",
                required = new[] { "contexts" },
                properties = new
                {
                    contexts = new
                    {
                        type = "array",
                        items = new
                        {
                            type = "object",
                            required = new[] { "instance_id", "document_id", "document_path", "cad_version" },
                            properties = new
                            {
                                instance_id = new { type = "string" },
                                document_id = new { type = "string" },
                                document_path = new { type = new[] { "string", "null" } },
                                cad_version = new { type = "string" }
                            },
                            additionalProperties = false
                        }
                    }
                },
                additionalProperties = false
            },
            annotations = ReadOnlyAnnotations()
        },
        new
        {
            name = "select_entities",
            title = "Save ZWCAD selection",
            description = "Save a selection set from the specified ZWCAD document and return its selection_id, JSON file path, summary, and entity details when the selection is within the server detail threshold. Use selection_mode=user_choice to ask the user to select entities, or selection_mode=preselection to save entities already selected in ZWCAD. Pass the returned selection_id to run_csharp, run_lisp, or capture.",
            inputSchema = new
            {
                type = "object",
                required = new[] { "instance_id", "document_id" },
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_mode = new
                    {
                        type = "string",
                        @enum = new[] { "user_choice", "preselection" },
                        @default = "user_choice"
                    },
                    prompt = new { type = "string", description = "Prompt shown in ZWCAD for user_choice mode." },
                    label = new { type = "string", description = "Optional human-readable label." },
                    user_interaction_timeout_ms = InteractionTimeout()
                },
                additionalProperties = false
            },
            outputSchema = SelectionOutputSchema(),
            annotations = new
            {
                readOnlyHint = false,
                destructiveHint = false,
                idempotentHint = false,
                openWorldHint = false
            }
        },
        new
        {
            name = "run_csharp",
            title = "Run C# in ZWCAD",
            description = "Compile and execute trusted C# code in the specified active ZWCAD document. The code argument is a method body, not a complete program. It is wrapped as IZwcadScript.Execute(ZwcadScriptContext Cad) with common System, LINQ, System.Numerics, threading, ZWCAD, and plugin namespaces imported. Use Cad.Document, Cad.Database, Cad.Editor, Cad.Selection, Cad.CancellationToken, Cad.WriteLine(value), and Cad.ThrowIfCancellationRequested(). If selection_id is provided, the saved selection is resolved at execution time and exposed through Cad.Selection. The script runs synchronously in the active ZWCAD command context. It is trusted code; do not create background threads, timers, long-lived event handlers, or persistent static state. There is no implicit database transaction.",
            inputSchema = new
            {
                type = "object",
                required = new[] { "instance_id", "document_id", "code" },
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = SelectionId(),
                    code = new { type = "string", minLength = 1, description = "C# method-body code inserted into IZwcadScript.Execute." },
                    timeout_ms = new { type = "integer", minimum = 1000, maximum = 900000, @default = 30000 }
                },
                additionalProperties = false
            },
            outputSchema = ExecutionOutputSchema(),
            annotations = new
            {
                readOnlyHint = false,
                destructiveHint = true,
                idempotentHint = false,
                openWorldHint = true
            }
        },
        new
        {
            name = "run_lisp",
            title = "Run LISP in ZWCAD",
            description = "Evaluate one or more ZWCAD LISP expressions in the specified active ZWCAD document. The code is wrapped in (progn ...), and a supplied selection_id is exposed as *zwmcp-selection*. Interactive functions such as ssget, entsel, and getpoint may wait for user input in ZWCAD. The code runs in the active ZWCAD command context and may modify the drawing or execute CAD commands.",
            inputSchema = new
            {
                type = "object",
                required = new[] { "instance_id", "document_id", "code" },
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = SelectionId(),
                    code = new { type = "string", minLength = 1, description = "One or more ZWCAD LISP expressions." },
                    timeout_ms = new { type = "integer", minimum = 1000, maximum = 900000, @default = 30000 }
                },
                additionalProperties = false
            },
            outputSchema = ExecutionOutputSchema(),
            annotations = new
            {
                readOnlyHint = false,
                destructiveHint = true,
                idempotentHint = false,
                openWorldHint = true
            }
        },
        new
        {
            name = "capture",
            title = "Capture ZWCAD PNG",
            description = "Capture a PNG image from the specified active ZWCAD document. Use source=selection_id to capture an existing saved selection, or source=window to ask the user to specify a rectangular window in ZWCAD. The PNG is returned directly as MCP image content and is not saved as a persistent file by default. This tool does not return PDF or entity details and does not modify CAD data.",
            inputSchema = new
            {
                type = "object",
                required = new[] { "instance_id", "document_id", "source" },
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    source = new
                    {
                        type = "string",
                        @enum = new[] { "selection_id", "window" }
                    },
                    selection_id = SelectionId(),
                    prompt = new { type = "string", description = "Prompt shown in ZWCAD when source=window." },
                    dpi = new { type = "integer", minimum = 72, maximum = 600, @default = 150, description = "PNG rendering resolution." },
                    user_interaction_timeout_ms = InteractionTimeout()
                },
                additionalProperties = false
            },
            outputSchema = CaptureOutputSchema(),
            annotations = new
            {
                readOnlyHint = true,
                destructiveHint = false,
                idempotentHint = true,
                openWorldHint = false
            }
        }
    };

    private static object EmptyInput() => new
    {
        type = "object",
        additionalProperties = false
    };

    private static object InstanceId() => new
    {
        type = "string",
        description = "ZWCAD instance_id returned by get_zwcad_context."
    };

    private static object DocumentId() => new
    {
        type = "string",
        description = "ZWCAD document_id returned by get_zwcad_context. The document must remain active for interactive operations."
    };

    private static object SelectionId() => new
    {
        type = "string",
        description = "Opaque selection_id returned by select_entities. Pass it unchanged; do not invent or modify it."
    };

    private static object InteractionTimeout() => new
    {
        type = "integer",
        minimum = 1000,
        maximum = 900000,
        @default = 600000
    };

    private static object ReadOnlyAnnotations() => new
    {
        readOnlyHint = true,
        destructiveHint = false,
        idempotentHint = true,
        openWorldHint = false
    };

    private static object SelectionOutputSchema() => new
    {
        type = "object",
        required = new[] { "selection_id", "selection_path", "entity_count", "summary", "truncated" },
        properties = new
        {
            selection_id = new { type = "string" },
            selection_path = new { type = "string" },
            entity_count = new { type = "integer" },
            truncated = new { type = "boolean" },
            summary = new { type = "object" },
            entities = new { type = "array", items = new { type = "object" }, description = "Included only when the entity count is at most 500." }
        },
        additionalProperties = false
    };

    private static object ExecutionOutputSchema() => new
    {
        type = "object",
        required = new[] { "status", "output" },
        properties = new
        {
            status = new { type = "string" },
            result = new { type = new[] { "object", "null" } },
            output = new { type = "array", items = new { type = "string" } },
            diagnostics = new { type = "array", items = new { type = "object" } },
            message = new { type = new[] { "string", "null" } }
        },
        additionalProperties = false
    };

    private static object CaptureOutputSchema() => new
    {
        type = "object",
        required = new[] { "status", "width", "height", "dpi" },
        properties = new
        {
            status = new { type = "string" },
            width = new { type = "integer" },
            height = new { type = "integer" },
            dpi = new { type = "integer" },
            message = new { type = new[] { "string", "null" } }
        },
        additionalProperties = false
    };
}

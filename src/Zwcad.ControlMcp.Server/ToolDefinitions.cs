namespace Zwcad.ControlMcp.Server;

internal static class ToolDefinitions
{
    public static object[] All { get; } =
    {
        new
        {
            name = "list_zwcad_instances",
            title = "List running ZWCAD instances",
            description = "List ZWCAD processes currently running the control plugin. Use instance_id explicitly when more than one ZWCAD process is available.",
            inputSchema = new { type = "object", properties = new { }, additionalProperties = false }
        },
        new
        {
            name = "list_documents",
            title = "List open ZWCAD drawings",
            description = "List all DWG documents in one ZWCAD instance and identify the active document. Use the returned document_id in later CAD calls.",
            inputSchema = new
            {
                type = "object",
                properties = new { instance_id = InstanceId() },
                additionalProperties = false
            }
        },
        new
        {
            name = "save_selection",
            title = "Save a ZWCAD selection snapshot",
            description = "Save a ZWCAD selection as a JSON snapshot. With selection_mode=user_choice, ask the engineer to select entities; with selection_mode=preselection, save the entities already selected in ZWCAD. Geometry and common properties are always saved.",
            inputSchema = new
            {
                type = "object",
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
                    prompt = new
                    {
                        type = "string",
                        description = "Prompt shown in ZWCAD when selection_mode is user_choice. Ignored for preselection."
                    },
                    label = new { type = "string", description = "Optional label for the snapshot." },
                    max_entities = new
                    {
                        type = "integer",
                        minimum = 1,
                        maximum = 5000,
                        @default = 500
                    },
                    user_interaction_timeout_ms = new
                    {
                        type = "integer",
                        minimum = 1000,
                        maximum = 900000,
                        @default = 600000
                    }
                },
                additionalProperties = false
            }
        },
        new
        {
            name = "read_selection",
            title = "Read a saved ZWCAD selection snapshot",
            description = "Read the JSON snapshot previously saved by save_selection. This tool does not query or refresh ZWCAD. Pass selection_ref directly to run_Csharp, run_lisp, or capture when the operation needs the actual CAD selection.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    selection_ref = SelectionRef()
                },
                required = new[] { "selection_ref" },
                additionalProperties = false
            }
        },
        new
        {
            name = "run_Csharp",
            title = "Run C# in ZWCAD",
            description = "Compile C# with Roslyn and execute it in the active ZWCAD command context. The submitted code is the body of IZwcadScript.Execute and can use the Cad global. If selection_ref is provided, the plugin injects the referenced entities into Cad.Selection. Do not create background threads, timers, long-lived event handlers, or static state; the script assembly remains loaded for the ZWCAD process lifetime.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_ref = SelectionRef(),
                    code = new { type = "string", description = "C# method-body code. Use 'return value;' to return a result." },
                    timeout_ms = new { type = "integer", minimum = 1000, maximum = 900000, @default = 30000 }
                },
                required = new[] { "code" },
                additionalProperties = false
            }
        },
        new
        {
            name = "run_lisp",
            title = "Run LISP in ZWCAD",
            description = "Evaluate ZWCAD LISP directly in the active command context. Interactive functions such as ssget, entsel, and getpoint are allowed. If selection_ref is provided, the plugin injects it as *zwmcp-selection*. Do not leave persistent global state, event handlers, or background work behind.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_ref = SelectionRef(),
                    code = new { type = "string", description = "One or more ZWCAD LISP expressions." },
                    timeout_ms = new { type = "integer", minimum = 1000, maximum = 900000, @default = 30000 }
                },
                required = new[] { "code" },
                additionalProperties = false
            }
        },
        new
        {
            name = "capture",
            title = "Capture a ZWCAD view or selection",
            description = "Create optional PDF and/or PNG visual output from a saved selection, an interactive selection, or a window/crossing window. This tool does not save a selection snapshot and does not rely on a pre-existing implied selection.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_ref = SelectionRef(),
                    source = new
                    {
                        type = "string",
                        @enum = new[] { "selection_ref", "user_choice", "window", "crossing" },
                        @default = "selection_ref"
                    },
                    prompt = new { type = "string", description = "Prompt for interactive selection sources." },
                    include_pdf = new { type = "boolean", @default = true },
                    include_png = new { type = "boolean", @default = false },
                    user_interaction_timeout_ms = new
                    {
                        type = "integer",
                        minimum = 1000,
                        maximum = 900000,
                        @default = 600000
                    }
                },
                additionalProperties = false
            }
        }
    };

    private static object InstanceId() => new
    {
        type = "string",
        description = "ZWCAD instance_id from list_zwcad_instances. Required when multiple instances run."
    };

    private static object DocumentId() => new
    {
        type = "string",
        description = "Stable document_id from list_documents. The drawing must remain active for interactive operations."
    };

    private static object SelectionRef() => new
    {
        type = "string",
        description = "selection_ref returned by save_selection. It is resolved by the plugin only when a CAD operation needs it."
    };
}

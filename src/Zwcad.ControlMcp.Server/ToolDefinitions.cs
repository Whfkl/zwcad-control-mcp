namespace Zwcad.ControlMcp.Server;

internal static class ToolDefinitions
{
    public static object[] All { get; } =
    {
        new
        {
            name = "list_zwcad_instances",
            title = "List running ZWCAD instances",
            description =
                "List ZWCAD processes currently running the control plugin. " +
                "Use instance_id explicitly when more than one ZWCAD process is available.",
            inputSchema = new
            {
                type = "object",
                properties = new { },
                additionalProperties = false
            }
        },
        new
        {
            name = "list_documents",
            title = "List open ZWCAD drawings",
            description =
                "List all DWG documents in one ZWCAD instance and identify the active document. " +
                "Use the returned document_id in every later CAD call.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId()
                },
                additionalProperties = false
            }
        },
        new
        {
            name = "list_selection_contexts",
            title = "List saved ZWCAD selections",
            description =
                "List persistent selection contexts. Use this when the prior selection_id " +
                "is not present in conversation context.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId()
                },
                additionalProperties = false
            }
        },
        new
        {
            name = "get_selection_context",
            title = "Get a saved ZWCAD selection",
            description =
                "Reload a persistent selection by selection_id, validate its handles, and " +
                "return structured entities and optional native-plot visual context. " +
                "Set include_png=true for multimodal models; text-only models can leave it false.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = SelectionId(),
                    include_pdf = new
                    {
                        type = "boolean",
                        description =
                            "Embed the ZWCAD-native vector PDF. Leave false when PNG or text-only output is sufficient.",
                        @default = false
                    },
                    include_png = new
                    {
                        type = "boolean",
                        description =
                            "Return a PNG image rendered at 150 DPI from the ZWCAD-native PDF plot. " +
                            "Enable this for multimodal models; leave false for text-only models.",
                        @default = false
                    },
                    include_geometry = new { type = "boolean", @default = true },
                    include_properties = new { type = "boolean", @default = true },
                    max_entities = new
                    {
                        type = "integer",
                        minimum = 1,
                        maximum = 5000,
                        @default = 500
                    }
                },
                required = new[] { "selection_id" },
                additionalProperties = false
            }
        },
        new
        {
            name = "run_Csharp",
            title = "Run C# in ZWCAD",
            description =
                "Compile C# with Roslyn and execute it in the active ZWCAD command context. " +
                "The submitted code is the body of IZwcadScript.Execute and can use the Cad global. " +
                "Interactive Editor prompts are allowed.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = SelectionId(),
                    code = new
                    {
                        type = "string",
                        description = "C# method-body code. Use 'return value;' to return a result."
                    },
                    timeout_ms = new
                    {
                        type = "integer",
                        minimum = 1000,
                        maximum = 900000,
                        @default = 30000
                    }
                },
                required = new[] { "code" },
                additionalProperties = false
            }
        },
        new
        {
            name = "run_lisp",
            title = "Run LISP in ZWCAD",
            description =
                "Evaluate ZWCAD LISP directly in the active command context. " +
                "Interactive functions such as ssget, entsel, and getpoint are allowed.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = SelectionId(),
                    code = new
                    {
                        type = "string",
                        description = "One or more ZWCAD LISP expressions."
                    },
                    timeout_ms = new
                    {
                        type = "integer",
                        minimum = 1000,
                        maximum = 900000,
                        @default = 30000
                    }
                },
                required = new[] { "code" },
                additionalProperties = false
            }
        },
        new
        {
            name = "inspect_selection",
            title = "Inspect a ZWCAD selection",
            description =
                "Ask the engineer to select a region or entities in ZWCAD, then return " +
                "structured entity geometry/properties and optional native-plot visual context. " +
                "Set include_png=true for multimodal models; text-only models can leave it false.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    instance_id = InstanceId(),
                    document_id = DocumentId(),
                    selection_id = new
                    {
                        type = "string",
                        description =
                            "Optional existing selection_id to update and increment its revision."
                    },
                    selection_label = new
                    {
                        type = "string",
                        description = "Human-readable label persisted with the selection context."
                    },
                    prompt = new
                    {
                        type = "string",
                        description = "Purpose shown to the engineer at the ZWCAD command line."
                    },
                    selection_mode = new
                    {
                        type = "string",
                        @enum = new[] { "user_choice", "objects", "window", "crossing", "implied" },
                        @default = "user_choice"
                    },
                    include_pdf = new
                    {
                        type = "boolean",
                        description =
                            "Embed the ZWCAD-native vector PDF. Leave false when PNG or text-only output is sufficient.",
                        @default = false
                    },
                    include_png = new
                    {
                        type = "boolean",
                        description =
                            "Return a PNG image rendered at 150 DPI from the ZWCAD-native PDF plot. " +
                            "Enable this for multimodal models; leave false for text-only models.",
                        @default = false
                    },
                    include_geometry = new { type = "boolean", @default = true },
                    include_properties = new { type = "boolean", @default = true },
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
        }
    };

    private static object InstanceId() => new
    {
        type = "string",
        description =
            "ZWCAD instance_id from list_zwcad_instances. Required when multiple instances run."
    };

    private static object DocumentId() => new
    {
        type = "string",
        description =
            "Stable document_id from list_documents. The drawing must remain active for interactive operations."
    };

    private static object SelectionId() => new
    {
        type = "string",
        description =
            "Persistent selection_id returned by inspect_selection or list_selection_contexts."
    };
}

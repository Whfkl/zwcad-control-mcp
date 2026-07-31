namespace Zwcad.ControlMcp.Server;

internal static class ToolDefinitions
{
    public static object[] All { get; } =
    {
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
                "Ask the engineer to select a region or entities in ZWCAD, then return both " +
                "a PNG view and structured entity geometry/properties for multimodal understanding.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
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
                    screenshot = new { type = "boolean", @default = true },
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
}


using System.Text.Json;
using Zwcad.ControlMcp.Contracts;
using Zwcad.ControlMcp.Server;
using Xunit;

namespace Zwcad.ControlMcp.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void InstanceRegistrationUsesTheSharedDataContractFormat()
    {
        const string json =
            "{\"cad_install_directory\":\"C:\\\\ZWCAD\",\"cad_version\":\"24.0\"," +
            "\"instance_id\":\"zwcad_42_123\",\"pipe_name\":\"zwcad-control-mcp-v2-42\"," +
            "\"process_id\":42,\"process_start_utc_ticks\":123," +
            "\"registered_at_utc\":\"\\/Date(0)\\/\"}";

        var registration = ZwcadInstanceRegistry.DeserializeRegistration(json);

        Assert.NotNull(registration);
        Assert.Equal("zwcad_42_123", registration.InstanceId);
        Assert.Equal(42, registration.ProcessId);
        Assert.Equal("zwcad-control-mcp-v2-42", registration.PipeName);
        Assert.Equal(@"C:\ZWCAD", registration.CadInstallDirectory);
    }

    [Fact]
    public void CadRequestUsesSnakeCaseWireNames()
    {
        var request = new CadRequest
        {
            RequestId = "request-1",
            Operation = "inspect_selection",
            IncludeGeometry = true,
            InteractionTimeoutMs = 12345
        };

        var json = JsonSerializer.Serialize(request, IpcJson.Options);

        Assert.Contains("\"request_id\":\"request-1\"", json);
        Assert.Contains("\"include_geometry\":true", json);
        Assert.Contains("\"interaction_timeout_ms\":12345", json);
    }

    [Fact]
    public void VersionTwoExposesContextAndControlTools()
    {
        var json = JsonSerializer.Serialize(ToolDefinitions.All, ServerJson.Options);

        Assert.Contains("\"name\":\"run_Csharp\"", json);
        Assert.Contains("\"name\":\"run_lisp\"", json);
        Assert.Contains("\"name\":\"inspect_selection\"", json);
        Assert.Contains("\"name\":\"list_zwcad_instances\"", json);
        Assert.Contains("\"name\":\"list_documents\"", json);
        Assert.Contains("\"name\":\"list_selection_contexts\"", json);
        Assert.Contains("\"name\":\"get_selection_context\"", json);
        Assert.Contains("\"inputSchema\":", json);
        Assert.Contains("\"additionalProperties\":false", json);
        Assert.Equal(7, ToolDefinitions.All.Length);
    }
}

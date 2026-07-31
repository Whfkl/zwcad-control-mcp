using System.Text.Json;
using Zwcad.ControlMcp.Contracts;
using Zwcad.ControlMcp.Server;
using Xunit;

namespace Zwcad.ControlMcp.Tests;

public sealed class ProtocolTests
{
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
    public void InitialReleaseExposesThreeTools()
    {
        var json = JsonSerializer.Serialize(ToolDefinitions.All, ServerJson.Options);

        Assert.Contains("\"name\":\"run_Csharp\"", json);
        Assert.Contains("\"name\":\"run_lisp\"", json);
        Assert.Contains("\"name\":\"inspect_selection\"", json);
        Assert.Contains("\"inputSchema\":", json);
        Assert.Contains("\"additionalProperties\":false", json);
        Assert.Equal(3, ToolDefinitions.All.Length);
    }
}

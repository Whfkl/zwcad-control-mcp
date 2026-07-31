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
            "\"instance_id\":\"zwcad_42_123\",\"pipe_name\":\"zwcad-control-mcp-v3-42\"," +
            "\"process_id\":42,\"process_start_utc_ticks\":123,\"protocol_version\":3," +
            "\"registered_at_utc\":\"\\/Date(0)\\/\"}";

        var registration = ZwcadInstanceRegistry.DeserializeRegistration(json);

        Assert.NotNull(registration);
        Assert.Equal("zwcad_42_123", registration.InstanceId);
        Assert.Equal(42, registration.ProcessId);
        Assert.Equal("zwcad-control-mcp-v3-42", registration.PipeName);
        Assert.Equal(3, registration.ProtocolVersion);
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
    public void VersionThreeExposesPdfContextAndControlTools()
    {
        var json = JsonSerializer.Serialize(ToolDefinitions.All, ServerJson.Options);

        Assert.Contains("\"name\":\"run_Csharp\"", json);
        Assert.Contains("\"name\":\"run_lisp\"", json);
        Assert.Contains("\"name\":\"inspect_selection\"", json);
        Assert.Contains("\"name\":\"list_zwcad_instances\"", json);
        Assert.Contains("\"name\":\"list_documents\"", json);
        Assert.Contains("\"name\":\"list_selection_contexts\"", json);
        Assert.Contains("\"name\":\"get_selection_context\"", json);
        Assert.Contains("\"include_pdf\"", json);
        Assert.DoesNotContain("\"screenshot\"", json);
        Assert.Equal(3, ControlProtocol.Version);
        Assert.Contains("\"inputSchema\":", json);
        Assert.Contains("\"additionalProperties\":false", json);
        Assert.Equal(7, ToolDefinitions.All.Length);
    }

    [Fact]
    public void SelectionPdfIsReturnedAsAnEmbeddedResource()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "zwcad-control-mcp-test-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, "%PDF-test"u8.ToArray());
        try
        {
            var result = McpServer.ToToolResult(new CadResponse
            {
                RequestId = "request-1",
                Status = "completed",
                ResultJson = "{\"kind\":\"selection_context\"}",
                FilePath = path,
                FileName = "selection.pdf",
                FileMimeType = "application/pdf"
            });

            var json = JsonSerializer.Serialize(result, ServerJson.Options);

            Assert.Contains("\"type\":\"resource\"", json);
            Assert.Contains("\"mimeType\":\"application/pdf\"", json);
            Assert.Contains("\"blob\":\"JVBERi10ZXN0\"", json);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

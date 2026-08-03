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
            "\"instance_id\":\"zwcad_42_123\",\"pipe_name\":\"zwcad-control-mcp-v4-42\"," +
            "\"process_id\":42,\"process_start_utc_ticks\":123,\"protocol_version\":4," +
            "\"registered_at_utc\":\"\\/Date(0)\\/\"}";

        var registration = ZwcadInstanceRegistry.DeserializeRegistration(json);

        Assert.NotNull(registration);
        Assert.Equal("zwcad_42_123", registration.InstanceId);
        Assert.Equal(42, registration.ProcessId);
        Assert.Equal("zwcad-control-mcp-v4-42", registration.PipeName);
        Assert.Equal(4, registration.ProtocolVersion);
        Assert.Equal(@"C:\ZWCAD", registration.CadInstallDirectory);
    }

    [Fact]
    public void CadRequestUsesSnakeCaseWireNames()
    {
        var request = new CadRequest
        {
            RequestId = "request-1",
            Operation = "save_selection",
            IncludePng = true,
            IncludeGeometry = true,
            InteractionTimeoutMs = 12345
        };

        var json = JsonSerializer.Serialize(request, IpcJson.Options);

        Assert.Contains("\"request_id\":\"request-1\"", json);
        Assert.Contains("\"include_png\":true", json);
        Assert.Contains("\"include_geometry\":true", json);
        Assert.Contains("\"interaction_timeout_ms\":12345", json);
    }

    [Fact]
    public void VersionFourExposesOptionalVisualContextAndControlTools()
    {
        var json = JsonSerializer.Serialize(ToolDefinitions.All, ServerJson.Options);

        Assert.Contains("\"name\":\"run_Csharp\"", json);
        Assert.Contains("\"name\":\"run_lisp\"", json);
        Assert.Contains("\"name\":\"save_selection\"", json);
        Assert.Contains("\"name\":\"read_selection\"", json);
        Assert.Contains("\"name\":\"capture\"", json);
        Assert.Contains("\"name\":\"list_zwcad_instances\"", json);
        Assert.Contains("\"name\":\"list_documents\"", json);
        Assert.Contains("\"include_pdf\"", json);
        Assert.Contains("\"include_png\"", json);
        Assert.Contains("\"enum\":[\"user_choice\",\"preselection\"]", json);
        Assert.Contains("\"enum\":[\"selection_ref\",\"user_choice\",\"window\",\"crossing\"]", json);
        Assert.DoesNotContain("\"screenshot\"", json);
        Assert.Equal(4, ControlProtocol.Version);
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

    [Fact]
    public void SelectionPngIsReturnedAsImageContent()
    {
        var png = new byte[24];
        png[0] = 0x89;
        png[1] = (byte)'P';
        png[2] = (byte)'N';
        png[3] = (byte)'G';
        png[4] = 0x0D;
        png[5] = 0x0A;
        png[6] = 0x1A;
        png[7] = 0x0A;
        png[18] = 0x09;
        png[19] = 0xB0;
        png[22] = 0x06;
        png[23] = 0xDA;
        var dimensions = SelectionImageRenderer.ReadPngDimensions(png);
        var image = new SelectionImageCapture(
            @"C:\captures\selection.png",
            png,
            dimensions.Width,
            dimensions.Height,
            150);

        var result = McpServer.ToToolResult(
            new CadResponse
            {
                RequestId = "request-2",
                Status = "completed",
                ResultJson = "{\"kind\":\"selection_context\"}"
            },
            includePdf: false,
            image: image);

        var json = JsonSerializer.Serialize(result, ServerJson.Options);

        Assert.Equal(2480, dimensions.Width);
        Assert.Equal(1754, dimensions.Height);
        Assert.Contains("\"type\":\"image\"", json);
        Assert.Contains("\"mimeType\":\"image/png\"", json);
        Assert.Contains("\"png_generated\":true", json);
        Assert.Contains("\"png_width\":2480", json);
        Assert.DoesNotContain("\"type\":\"resource\"", json);
    }
}

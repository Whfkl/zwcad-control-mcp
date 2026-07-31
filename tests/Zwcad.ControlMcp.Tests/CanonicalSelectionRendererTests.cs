using System.Text.Json;
using Zwcad.ControlMcp.Server;
using Xunit;

namespace Zwcad.ControlMcp.Tests;

public sealed class CanonicalSelectionRendererTests
{
    [Fact]
    public void RendersDeterministicOverviewAndDetailImages()
    {
        const string json = """
            {
              "kind": "selection_context",
              "bounds_wcs": { "min": [0, 0, 0], "max": [100, 100, 0] },
              "entities": [
                {
                  "handle": "A1",
                  "type": "CIRCLE",
                  "bounds_wcs": { "min": [10, 10, 0], "max": [90, 90, 0] },
                  "properties": { "center": "50,50,0", "radius": "40" },
                  "vertices": []
                }
              ]
            }
            """;
        using var document = JsonDocument.Parse(json);
        var images = new CanonicalSelectionRenderer().Render(
            document.RootElement,
            "renderer-test-" + Guid.NewGuid().ToString("N"));

        try
        {
            Assert.Equal(2, images.Count);
            Assert.All(images, image =>
            {
                Assert.True(image.PngBytes.Length > 1000);
                Assert.True(image.Width >= 512);
                Assert.True(image.Height >= 512);
                Assert.True(File.Exists(image.Path));
            });
        }
        finally
        {
            foreach (var image in images)
            {
                if (File.Exists(image.Path))
                {
                    File.Delete(image.Path);
                }
            }
        }
    }
}

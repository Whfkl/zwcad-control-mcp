using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.Json;

namespace Zwcad.ControlMcp.Server;

internal sealed class CanonicalSelectionRenderer
{
    private const int LongEdge = 2048;

    public IReadOnlyList<CanonicalImage> Render(
        JsonElement selection,
        string requestId)
    {
        if (!selection.TryGetProperty("kind", out var kind) ||
            kind.GetString() != "selection_context" ||
            !selection.TryGetProperty("bounds_wcs", out var bounds))
        {
            return Array.Empty<CanonicalImage>();
        }

        var min = ReadPoint(bounds.GetProperty("min"));
        var max = ReadPoint(bounds.GetProperty("max"));
        if (!IsFinite(min.X) || !IsFinite(min.Y) ||
            !IsFinite(max.X) || !IsFinite(max.Y))
        {
            return Array.Empty<CanonicalImage>();
        }

        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZwcadControlMcp",
            "captures");
        Directory.CreateDirectory(directory);
        return new[]
        {
            RenderImage(selection, requestId, directory, "overview", min, max, 0.25),
            RenderImage(selection, requestId, directory, "detail", min, max, 0.08)
        };
    }

    private static CanonicalImage RenderImage(
        JsonElement selection,
        string requestId,
        string directory,
        string role,
        PointD min,
        PointD max,
        double margin)
    {
        var view = CreateView(min, max, margin);
        using var bitmap = new Bitmap(view.PixelWidth, view.PixelHeight);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint =
            System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(Color.FromArgb(31, 39, 48));

        using var geometryPen = new Pen(Color.FromArgb(235, 240, 245), 2f);
        geometryPen.LineJoin = LineJoin.Round;
        using var fallbackPen = new Pen(Color.FromArgb(89, 191, 255), 1.5f)
        {
            DashStyle = DashStyle.Dash
        };
        using var labelBrush = new SolidBrush(Color.FromArgb(126, 211, 255));
        using var font = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);

        if (selection.TryGetProperty("entities", out var entities))
        {
            foreach (var entity in entities.EnumerateArray())
            {
                DrawEntity(
                    graphics,
                    entity,
                    view,
                    geometryPen,
                    fallbackPen,
                    labelBrush,
                    font);
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        var bytes = stream.ToArray();
        var path = Path.Combine(
            directory,
            $"{requestId}-canonical-{role}.png");
        File.WriteAllBytes(path, bytes);
        return new CanonicalImage(
            role,
            path,
            bytes,
            view.PixelWidth,
            view.PixelHeight,
            new[] { view.MinX, view.MinY, view.MaxX, view.MaxY });
    }

    private static void DrawEntity(
        Graphics graphics,
        JsonElement entity,
        RenderView view,
        Pen geometryPen,
        Pen fallbackPen,
        Brush labelBrush,
        Font font)
    {
        var type = entity.GetProperty("type").GetString() ?? string.Empty;
        var handle = entity.GetProperty("handle").GetString() ?? string.Empty;
        var properties = entity.TryGetProperty("properties", out var propertyElement)
            ? propertyElement
            : default;
        var vertices = entity.TryGetProperty("vertices", out var vertexElement)
            ? vertexElement.EnumerateArray().Select(ReadPoint).ToArray()
            : Array.Empty<PointD>();
        var drawn = false;

        if (type == "LINE" && vertices.Length >= 2)
        {
            graphics.DrawLine(
                geometryPen,
                view.Map(vertices[0]),
                view.Map(vertices[1]));
            drawn = true;
        }
        else if (type == "LWPOLYLINE" && vertices.Length >= 2)
        {
            var points = vertices.Select(view.Map).ToArray();
            graphics.DrawLines(geometryPen, points);
            if (ReadProperty(properties, "closed") == "True")
            {
                graphics.DrawLine(geometryPen, points[points.Length - 1], points[0]);
            }

            drawn = true;
        }
        else if (type == "CIRCLE")
        {
            var center = ParsePoint(ReadProperty(properties, "center"));
            var radius = ParseDouble(ReadProperty(properties, "radius"));
            if (center.HasValue && radius > 0)
            {
                DrawEllipse(graphics, geometryPen, view, center.Value, radius);
                drawn = true;
            }
        }
        else if (type == "ARC")
        {
            var center = ParsePoint(ReadProperty(properties, "center"));
            var radius = ParseDouble(ReadProperty(properties, "radius"));
            var start = ParseDouble(ReadProperty(properties, "start_angle"));
            var end = ParseDouble(ReadProperty(properties, "end_angle"));
            if (center.HasValue && radius > 0)
            {
                while (end < start)
                {
                    end += Math.PI * 2;
                }

                var points = Enumerable.Range(0, 65)
                    .Select(index =>
                    {
                        var angle = start + (end - start) * index / 64d;
                        return view.Map(new PointD(
                            center.Value.X + Math.Cos(angle) * radius,
                            center.Value.Y + Math.Sin(angle) * radius));
                    })
                    .ToArray();
                graphics.DrawLines(geometryPen, points);
                drawn = true;
            }
        }

        if (!drawn &&
            entity.TryGetProperty("bounds_wcs", out var bounds))
        {
            var boundsMin = ReadPoint(bounds.GetProperty("min"));
            var boundsMax = ReadPoint(bounds.GetProperty("max"));
            var rectangle = view.MapBounds(boundsMin, boundsMax);
            graphics.DrawRectangle(
                fallbackPen,
                rectangle.X,
                rectangle.Y,
                rectangle.Width,
                rectangle.Height);
        }

        if (entity.TryGetProperty("bounds_wcs", out var labelBounds))
        {
            var labelPoint = view.Map(ReadPoint(labelBounds.GetProperty("min")));
            graphics.DrawString(handle, font, labelBrush, labelPoint.X + 3, labelPoint.Y + 3);
        }
    }

    private static void DrawEllipse(
        Graphics graphics,
        Pen pen,
        RenderView view,
        PointD center,
        double radius)
    {
        var topLeft = view.Map(new PointD(center.X - radius, center.Y + radius));
        var bottomRight = view.Map(new PointD(center.X + radius, center.Y - radius));
        graphics.DrawEllipse(
            pen,
            topLeft.X,
            topLeft.Y,
            bottomRight.X - topLeft.X,
            bottomRight.Y - topLeft.Y);
    }

    private static RenderView CreateView(PointD min, PointD max, double margin)
    {
        var width = Math.Max(max.X - min.X, 1e-6);
        var height = Math.Max(max.Y - min.Y, 1e-6);
        min = new PointD(min.X - width * margin, min.Y - height * margin);
        max = new PointD(max.X + width * margin, max.Y + height * margin);
        width = max.X - min.X;
        height = max.Y - min.Y;

        int pixelWidth;
        int pixelHeight;
        if (width >= height)
        {
            pixelWidth = LongEdge;
            pixelHeight = Math.Clamp(
                (int)Math.Round(LongEdge * height / width),
                512,
                LongEdge);
        }
        else
        {
            pixelHeight = LongEdge;
            pixelWidth = Math.Clamp(
                (int)Math.Round(LongEdge * width / height),
                512,
                LongEdge);
        }

        var imageAspect = pixelWidth / (double)pixelHeight;
        var worldAspect = width / height;
        if (worldAspect < imageAspect)
        {
            var expanded = height * imageAspect;
            var delta = (expanded - width) / 2;
            min = new PointD(min.X - delta, min.Y);
            max = new PointD(max.X + delta, max.Y);
        }
        else if (worldAspect > imageAspect)
        {
            var expanded = width / imageAspect;
            var delta = (expanded - height) / 2;
            min = new PointD(min.X, min.Y - delta);
            max = new PointD(max.X, max.Y + delta);
        }

        return new RenderView(min.X, min.Y, max.X, max.Y, pixelWidth, pixelHeight);
    }

    private static PointD ReadPoint(JsonElement point)
    {
        var values = point.EnumerateArray().Take(2).Select(item => item.GetDouble()).ToArray();
        return values.Length == 2
            ? new PointD(values[0], values[1])
            : new PointD(double.NaN, double.NaN);
    }

    private static string? ReadProperty(JsonElement properties, string name) =>
        properties.ValueKind == JsonValueKind.Object &&
        properties.TryGetProperty(name, out var value)
            ? value.GetString()
            : null;

    private static PointD? ParsePoint(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var values = text.Split(',')
            .Take(2)
            .Select(ParseDouble)
            .ToArray();
        return values.Length == 2 && values.All(IsFinite)
            ? new PointD(values[0], values[1])
            : null;
    }

    private static double ParseDouble(string? text) =>
        double.TryParse(
            text,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : double.NaN;

    private static bool IsFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    private readonly record struct PointD(double X, double Y);

    private sealed class RenderView
    {
        public RenderView(
            double minX,
            double minY,
            double maxX,
            double maxY,
            int pixelWidth,
            int pixelHeight)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
            PixelWidth = pixelWidth;
            PixelHeight = pixelHeight;
        }

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }
        public int PixelWidth { get; }
        public int PixelHeight { get; }

        public PointF Map(PointD point) => new(
            (float)((point.X - MinX) / (MaxX - MinX) * PixelWidth),
            (float)((MaxY - point.Y) / (MaxY - MinY) * PixelHeight));

        public RectangleF MapBounds(PointD min, PointD max)
        {
            var topLeft = Map(new PointD(min.X, max.Y));
            var bottomRight = Map(new PointD(max.X, min.Y));
            return RectangleF.FromLTRB(
                topLeft.X,
                topLeft.Y,
                bottomRight.X,
                bottomRight.Y);
        }
    }
}

internal sealed record CanonicalImage(
    string Role,
    string Path,
    byte[] PngBytes,
    int Width,
    int Height,
    double[] BoundsWcs);

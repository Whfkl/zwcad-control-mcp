using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Zwcad.ControlMcp.Contracts;
using ZwSoft.ZwCAD.DatabaseServices;
using ZwSoft.ZwCAD.EditorInput;
using ZwSoft.ZwCAD.Geometry;
using CadApplication = ZwSoft.ZwCAD.ApplicationServices.Application;
using CadDocument = ZwSoft.ZwCAD.ApplicationServices.Document;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class SelectionInspector
{
    public CadResponse Inspect(CadRequest request, CadDocument document)
    {
        var editor = document.Editor;
        SelectionAcquireResult selection;
        using (var timeout = new SelectionPromptTimeout(
                   request.InteractionTimeoutMs))
        {
            selection = AcquireSelection(editor, request);
            if (timeout.IsExpired)
            {
                return new CadResponse
                {
                    RequestId = request.RequestId,
                    Status = "timeout",
                    Message = "The ZWCAD selection prompt timed out and was cancelled."
                };
            }
        }

        if (selection.Status == PromptStatus.Cancel)
        {
            return new CadResponse
            {
                RequestId = request.RequestId,
                Status = "cancelled_by_user",
                Message = "The user cancelled the ZWCAD selection."
            };
        }

        if (selection.Status != PromptStatus.OK || selection.Selection == null)
        {
            return new CadResponse
            {
                RequestId = request.RequestId,
                Status = "selection_failed",
                Message = $"Selection ended with status {selection.Status}."
            };
        }

        var objectIds = selection.Selection.GetObjectIds();
        var snapshot = new SelectionSnapshot
        {
            SelectionMode = request.SelectionMode ?? "user_choice",
            EntityCount = objectIds.Length,
            Truncated = objectIds.Length > request.MaxEntities,
            DrawingUnits = ReadDrawingUnits()
        };

        Extents3d? aggregateBounds = null;
        using (var transaction = document.Database.TransactionManager.StartTransaction())
        {
            var serializedCount = 0;
            foreach (var objectId in objectIds)
            {
                var entity = transaction.GetObject(objectId, OpenMode.ForRead, false) as Entity;
                if (entity == null)
                {
                    continue;
                }

                if (serializedCount < Math.Max(1, request.MaxEntities))
                {
                    var entitySnapshot = CreateEntitySnapshot(
                        entity,
                        request.IncludeGeometry,
                        request.IncludeProperties);
                    snapshot.Entities.Add(entitySnapshot);
                    serializedCount++;
                }

                if (TryGetExtents(entity, out var extents))
                {
                    if (aggregateBounds.HasValue)
                    {
                        var current = aggregateBounds.Value;
                        current.AddExtents(extents);
                        aggregateBounds = current;
                    }
                    else
                    {
                        aggregateBounds = extents;
                    }
                }
            }
        }

        snapshot.ReturnedEntityCount = snapshot.Entities.Count;
        if (aggregateBounds.HasValue)
        {
            snapshot.BoundsWcs = ToBounds(aggregateBounds.Value);
        }

        SelectionCapture? capture = null;
        if (request.Screenshot)
        {
            capture = CaptureSelectionImage(
                document,
                aggregateBounds,
                request.RequestId);
            snapshot.ScreenshotCaptured = capture != null;
            snapshot.ScreenshotPath = capture?.Path;
            snapshot.ScreenshotPngBytes = capture?.PngBytes.Length ?? 0;
        }

        return new CadResponse
        {
            RequestId = request.RequestId,
            Status = "completed",
            Message = $"Selected {objectIds.Length} entities.",
            ResultJson = WireJson.Serialize(snapshot),
            ImageBase64 = capture == null
                ? null
                : Convert.ToBase64String(capture.PngBytes),
            ImageMimeType = capture == null ? null : "image/png"
        };
    }

    private static SelectionAcquireResult AcquireSelection(Editor editor, CadRequest request)
    {
        var prompt = string.IsNullOrWhiteSpace(request.Prompt)
            ? "请选择需要 AI 理解的区域或实体"
            : request.Prompt;
        var mode = (request.SelectionMode ?? "user_choice").ToLowerInvariant();

        if (mode == "implied")
        {
            var implied = editor.SelectImplied();
            return new SelectionAcquireResult(implied.Status, implied.Value);
        }

        if (mode == "window" || mode == "crossing")
        {
            var first = editor.GetPoint("\n" + prompt + "：指定第一个角点");
            if (first.Status != PromptStatus.OK)
            {
                return new SelectionAcquireResult(first.Status, null);
            }

            var cornerOptions = new PromptCornerOptions("\n指定另一个角点", first.Value);
            var second = editor.GetCorner(cornerOptions);
            if (second.Status != PromptStatus.OK)
            {
                return new SelectionAcquireResult(second.Status, null);
            }

            var result = mode == "window"
                ? editor.SelectWindow(first.Value, second.Value)
                : editor.SelectCrossingWindow(first.Value, second.Value);
            return new SelectionAcquireResult(result.Status, result.Value);
        }

        var options = new PromptSelectionOptions
        {
            MessageForAdding = "\n" + prompt + "：",
            MessageForRemoval = "\n从 AI 检查范围中移除实体："
        };
        var selection = editor.GetSelection(options);
        return new SelectionAcquireResult(selection.Status, selection.Value);
    }

    private static EntitySnapshot CreateEntitySnapshot(
        Entity entity,
        bool includeGeometry,
        bool includeProperties)
    {
        var snapshot = new EntitySnapshot
        {
            Handle = entity.Handle.ToString(),
            Type = entity.GetRXClass().DxfName,
            Layer = entity.Layer,
            ColorIndex = entity.ColorIndex,
            Linetype = entity.Linetype,
            Visible = entity.Visible
        };

        if (TryGetExtents(entity, out var extents))
        {
            snapshot.BoundsWcs = ToBounds(extents);
        }

        if (includeProperties)
        {
            snapshot.Properties["lineweight"] = entity.LineWeight.ToString();
        }

        if (!includeGeometry)
        {
            return snapshot;
        }

        switch (entity)
        {
            case Line line:
                snapshot.Vertices.Add(Point(line.StartPoint));
                snapshot.Vertices.Add(Point(line.EndPoint));
                snapshot.Properties["length"] = Number(line.Length);
                break;
            case Circle circle:
                snapshot.Properties["center"] = PointText(circle.Center);
                snapshot.Properties["radius"] = Number(circle.Radius);
                snapshot.Properties["normal"] = VectorText(circle.Normal);
                break;
            case Arc arc:
                snapshot.Properties["center"] = PointText(arc.Center);
                snapshot.Properties["radius"] = Number(arc.Radius);
                snapshot.Properties["start_angle"] = Number(arc.StartAngle);
                snapshot.Properties["end_angle"] = Number(arc.EndAngle);
                snapshot.Properties["length"] = Number(arc.Length);
                break;
            case Polyline polyline:
                snapshot.Properties["closed"] = polyline.Closed.ToString();
                snapshot.Properties["length"] = Number(polyline.Length);
                TryAddArea(snapshot, polyline);
                for (var index = 0; index < polyline.NumberOfVertices; index++)
                {
                    snapshot.Vertices.Add(Point(polyline.GetPoint3dAt(index)));
                }
                break;
            case DBText text:
                snapshot.Properties["text"] = text.TextString;
                snapshot.Properties["position"] = PointText(text.Position);
                snapshot.Properties["height"] = Number(text.Height);
                snapshot.Properties["rotation"] = Number(text.Rotation);
                break;
            case MText mtext:
                snapshot.Properties["text"] = mtext.Contents;
                snapshot.Properties["location"] = PointText(mtext.Location);
                snapshot.Properties["text_height"] = Number(mtext.TextHeight);
                snapshot.Properties["rotation"] = Number(mtext.Rotation);
                break;
            case BlockReference block:
                snapshot.Properties["block_name"] = block.Name;
                snapshot.Properties["position"] = PointText(block.Position);
                snapshot.Properties["rotation"] = Number(block.Rotation);
                snapshot.Properties["scale"] = block.ScaleFactors.ToString();
                break;
        }

        return snapshot;
    }

    private static void TryAddArea(EntitySnapshot snapshot, Polyline polyline)
    {
        try
        {
            var area = polyline.Area;
            if (!double.IsNaN(area) && !double.IsInfinity(area))
            {
                snapshot.Properties["area"] = Number(area);
            }
        }
        catch
        {
            // Open polylines and malformed geometry may not expose an area.
        }
    }

    private static bool TryGetExtents(Entity entity, out Extents3d extents)
    {
        try
        {
            extents = entity.GeometricExtents;
            return true;
        }
        catch
        {
            extents = default;
            return false;
        }
    }

    private static SelectionCapture? CaptureSelectionImage(
        CadDocument document,
        Extents3d? bounds,
        string requestId)
    {
        try
        {
            if (bounds.HasValue)
            {
                var rectangle = ProjectToScreen(document.Editor, bounds.Value);
                if (rectangle.Width >= 2 && rectangle.Height >= 2)
                {
                    using var bitmap = new Bitmap(rectangle.Width, rectangle.Height);
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CopyFromScreen(
                            rectangle.Location,
                            System.Drawing.Point.Empty,
                            rectangle.Size,
                            CopyPixelOperation.SourceCopy);
                    }

                    if (HasVisualContent(bitmap))
                    {
                        return SaveCapture(bitmap, requestId);
                    }

                    PluginLog.Write(
                        "Screen-region capture was nearly uniform; " +
                        "falling back to CAD preview.");
                }
            }
        }
        catch (System.Exception exception)
        {
            PluginLog.Write(
                "Screen-region capture failed; falling back to CAD preview: " +
                exception);
        }

        try
        {
            using var preview = document.CapturePreviewImage(1280, 800);
            return preview == null ? null : SaveCapture(preview, requestId);
        }
        catch (System.Exception exception)
        {
            PluginLog.Write("CAD preview capture failed: " + exception);
            return null;
        }
    }

    private static Rectangle ProjectToScreen(Editor editor, Extents3d bounds)
    {
        var min = bounds.MinPoint;
        var max = bounds.MaxPoint;
        var corners = new[]
        {
            new Point3d(min.X, min.Y, min.Z),
            new Point3d(min.X, max.Y, min.Z),
            new Point3d(max.X, min.Y, min.Z),
            new Point3d(max.X, max.Y, min.Z),
            new Point3d(min.X, min.Y, max.Z),
            new Point3d(min.X, max.Y, max.Z),
            new Point3d(max.X, min.Y, max.Z),
            new Point3d(max.X, max.Y, max.Z)
        };
        var viewport = Convert.ToInt32(CadApplication.GetSystemVariable("CVPORT"));
        var projected = corners.Select(point => editor.PointToScreen(point, viewport)).ToArray();
        var left = (int)Math.Floor((double)projected.Min(point => point.X)) - 24;
        var top = (int)Math.Floor((double)projected.Min(point => point.Y)) - 24;
        var right = (int)Math.Ceiling((double)projected.Max(point => point.X)) + 24;
        var bottom = (int)Math.Ceiling((double)projected.Max(point => point.Y)) + 24;

        var virtualScreen = SystemInformation.VirtualScreen;
        left = Math.Max(left, virtualScreen.Left);
        top = Math.Max(top, virtualScreen.Top);
        right = Math.Min(right, virtualScreen.Right);
        bottom = Math.Min(bottom, virtualScreen.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static SelectionCapture SaveCapture(
        System.Drawing.Image image,
        string requestId)
    {
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        var bytes = stream.ToArray();
        var captureDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZwcadControlMcp",
            "captures");
        Directory.CreateDirectory(captureDirectory);
        var path = Path.Combine(captureDirectory, requestId + ".png");
        File.WriteAllBytes(path, bytes);
        PluginLog.Write(
            $"Selection screenshot captured: {path} ({bytes.Length} bytes).");
        return new SelectionCapture(path, bytes);
    }

    private static bool HasVisualContent(Bitmap bitmap)
    {
        var step = Math.Max(
            1,
            (int)Math.Ceiling(
                Math.Sqrt((bitmap.Width * (double)bitmap.Height) / 1_000_000d)));
        var minRed = 255;
        var minGreen = 255;
        var minBlue = 255;
        var maxRed = 0;
        var maxGreen = 0;
        var maxBlue = 0;

        for (var y = 0; y < bitmap.Height; y += step)
        {
            for (var x = 0; x < bitmap.Width; x += step)
            {
                var pixel = bitmap.GetPixel(x, y);
                minRed = Math.Min(minRed, pixel.R);
                minGreen = Math.Min(minGreen, pixel.G);
                minBlue = Math.Min(minBlue, pixel.B);
                maxRed = Math.Max(maxRed, pixel.R);
                maxGreen = Math.Max(maxGreen, pixel.G);
                maxBlue = Math.Max(maxBlue, pixel.B);
            }
        }

        return maxRed - minRed > 12 ||
               maxGreen - minGreen > 12 ||
               maxBlue - minBlue > 12;
    }

    private static BoundsSnapshot ToBounds(Extents3d extents) =>
        new BoundsSnapshot
        {
            Min = Point(extents.MinPoint),
            Max = Point(extents.MaxPoint)
        };

    private static double[] Point(Point3d point) => new[] { point.X, point.Y, point.Z };

    private static string PointText(Point3d point) =>
        string.Join(",", Point(point).Select(Number));

    private static string VectorText(Vector3d vector) =>
        string.Join(",", new[] { vector.X, vector.Y, vector.Z }.Select(Number));

    private static string Number(double value) =>
        value.ToString("G17", CultureInfo.InvariantCulture);

    private static string ReadDrawingUnits()
    {
        try
        {
            return Convert.ToString(
                       CadApplication.GetSystemVariable("INSUNITS"),
                       CultureInfo.InvariantCulture)
                   ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private sealed class SelectionAcquireResult
    {
        public SelectionAcquireResult(PromptStatus status, SelectionSet? selection)
        {
            Status = status;
            Selection = selection;
        }

        public PromptStatus Status { get; }

        public SelectionSet? Selection { get; }
    }

    private sealed class SelectionCapture
    {
        public SelectionCapture(string path, byte[] pngBytes)
        {
            Path = path;
            PngBytes = pngBytes;
        }

        public string Path { get; }

        public byte[] PngBytes { get; }
    }

    private sealed class SelectionPromptTimeout : IDisposable
    {
        private const uint WmKeyDown = 0x0100;
        private const uint WmKeyUp = 0x0101;
        private static readonly IntPtr EscapeKey = new IntPtr(0x1B);
        private readonly System.Threading.Timer? _timer;
        // 0 = active, 1 = expired, 2 = completed/disposed.
        private int _state;

        public SelectionPromptTimeout(int timeoutMilliseconds)
        {
            if (timeoutMilliseconds > 0)
            {
                _timer = new System.Threading.Timer(
                    CancelSelection,
                    null,
                    timeoutMilliseconds,
                    Timeout.Infinite);
            }
        }

        public bool IsExpired => Volatile.Read(ref _state) == 1;

        public void Dispose()
        {
            Interlocked.CompareExchange(ref _state, 2, 0);
            _timer?.Dispose();
        }

        private void CancelSelection(object? state)
        {
            if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
            {
                return;
            }

            var window = Process.GetCurrentProcess().MainWindowHandle;
            if (window == IntPtr.Zero)
            {
                PluginLog.Write(
                    "Selection timeout elapsed, but the ZWCAD window handle was unavailable.");
                return;
            }

            PostMessage(window, WmKeyDown, EscapeKey, IntPtr.Zero);
            PostMessage(window, WmKeyUp, EscapeKey, IntPtr.Zero);
            PluginLog.Write("Selection timeout elapsed; Escape was posted to ZWCAD.");
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(
            IntPtr window,
            uint message,
            IntPtr wParam,
            IntPtr lParam);
    }
}

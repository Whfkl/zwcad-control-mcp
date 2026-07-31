using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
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
        var selection = AcquireSelection(editor, request);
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
        using (var transaction = document.Database.TransactionManager.StartOpenCloseTransaction())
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

        string? imageBase64 = null;
        if (request.Screenshot)
        {
            imageBase64 = CaptureSelectionImage(document, aggregateBounds);
        }

        return new CadResponse
        {
            RequestId = request.RequestId,
            Status = "completed",
            Message = $"Selected {objectIds.Length} entities.",
            ResultJson = WireJson.Serialize(snapshot),
            ImageBase64 = imageBase64,
            ImageMimeType = imageBase64 == null ? null : "image/png"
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
            if (implied.Status == PromptStatus.OK)
            {
                return new SelectionAcquireResult(implied.Status, implied.Value);
            }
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

    private static string? CaptureSelectionImage(CadDocument document, Extents3d? bounds)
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

                    return ToPngBase64(bitmap);
                }
            }
        }
        catch
        {
            // Some graphics drivers do not permit CopyFromScreen; use CAD preview.
        }

        using var preview = document.CapturePreviewImage(1280, 800);
        return preview == null ? null : ToPngBase64(preview);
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
        var left = (int)Math.Floor(projected.Min(point => point.X)) - 24;
        var top = (int)Math.Floor(projected.Min(point => point.Y)) - 24;
        var right = (int)Math.Ceiling(projected.Max(point => point.X)) + 24;
        var bottom = (int)Math.Ceiling(projected.Max(point => point.Y)) + 24;

        var virtualScreen = SystemInformation.VirtualScreen;
        left = Math.Max(left, virtualScreen.Left);
        top = Math.Max(top, virtualScreen.Top);
        right = Math.Min(right, virtualScreen.Right);
        bottom = Math.Min(bottom, virtualScreen.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static string ToPngBase64(System.Drawing.Image image)
    {
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return Convert.ToBase64String(stream.ToArray());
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
}

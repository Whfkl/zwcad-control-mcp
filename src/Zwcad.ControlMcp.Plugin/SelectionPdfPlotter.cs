using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using ZwSoft.ZwCAD.ApplicationServices;
using ZwSoft.ZwCAD.DatabaseServices;
using ZwSoft.ZwCAD.Geometry;
using ZwSoft.ZwCAD.PlottingServices;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class SelectionPdfPlotter
{
    private const double MarginRatio = 0.05;

    public PdfPlotCapture Plot(
        Document document,
        Extents3d selectionBounds,
        string requestId)
    {
        if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
        {
            throw new InvalidOperationException(
                "ZWCAD is already processing another plot.");
        }

        var outputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZwcadControlMcp",
            "captures");
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(
            outputDirectory,
            requestId + "-selection.pdf");

        var window = CreatePlotWindow(document, selectionBounds);
        var layoutManager = LayoutManager.Current;
        var layoutId = layoutManager.GetLayoutId(layoutManager.CurrentLayout);
        string device;
        string media;

        using (var transaction =
               document.Database.TransactionManager.StartTransaction())
        {
            var layout = (Layout)transaction.GetObject(
                layoutId,
                OpenMode.ForRead);
            using var settings = new PlotSettings(layout.ModelType);
            settings.CopyFrom(layout);
            var validator = PlotSettingsValidator.Current;

            device = ResolvePdfDevice(validator.GetPlotDeviceList());
            validator.SetPlotConfigurationName(settings, device, null);
            validator.RefreshLists(settings);
            media = ResolveMedia(
                validator.GetCanonicalMediaNameList(settings));
            validator.SetCanonicalMediaName(settings, media);
            validator.SetPlotType(
                settings,
                ZwSoft.ZwCAD.DatabaseServices.PlotType.Window);
            validator.SetPlotWindowArea(settings, window);
            validator.SetUseStandardScale(settings, true);
            validator.SetStdScaleType(settings, StdScaleType.ScaleToFit);
            validator.SetPlotCentered(settings, true);
            validator.SetPlotRotation(
                settings,
                ChooseRotation(settings, window));

            using var info = new PlotInfo
            {
                Layout = layoutId,
                OverrideSettings = settings
            };
            using var infoValidator = new PlotInfoValidator
            {
                MediaMatchingPolicy = MatchingPolicy.MatchEnabled
            };
            infoValidator.Validate(info);

            using var engine = PlotFactory.CreatePublishEngine();
            engine.BeginPlot(null, null);
            engine.BeginDocument(
                info,
                document.Name,
                null,
                1,
                true,
                outputPath);
            using (var pageInfo = new PlotPageInfo())
            {
                engine.BeginPage(pageInfo, info, true, null);
                engine.BeginGenerateGraphics(null);
                engine.EndGenerateGraphics(null);
                engine.EndPage(null);
            }

            engine.EndDocument(null);
            engine.EndPlot(null);
        }

        if (!File.Exists(outputPath))
        {
            throw new IOException(
                "ZWCAD completed plotting but did not create the PDF file.");
        }

        var bytes = File.ReadAllBytes(outputPath);
        if (bytes.Length < 5 ||
            bytes[0] != (byte)'%' ||
            bytes[1] != (byte)'P' ||
            bytes[2] != (byte)'D' ||
            bytes[3] != (byte)'F')
        {
            throw new InvalidDataException(
                "ZWCAD plot output is not a valid PDF.");
        }

        PluginLog.Write(
            $"Selection PDF plotted: {outputPath} ({bytes.Length} bytes).");
        return new PdfPlotCapture(
            outputPath,
            bytes,
            device,
            media,
            window);
    }

    private static Extents2d CreatePlotWindow(
        Document document,
        Extents3d bounds)
    {
        var corners = new[]
        {
            new Point3d(bounds.MinPoint.X, bounds.MinPoint.Y, bounds.MinPoint.Z),
            new Point3d(bounds.MinPoint.X, bounds.MaxPoint.Y, bounds.MinPoint.Z),
            new Point3d(bounds.MaxPoint.X, bounds.MinPoint.Y, bounds.MaxPoint.Z),
            new Point3d(bounds.MaxPoint.X, bounds.MaxPoint.Y, bounds.MaxPoint.Z)
        };
        using var view = document.Editor.GetCurrentView();
        var wcsToDcs =
            Matrix3d.Rotation(
                -view.ViewTwist,
                view.ViewDirection,
                view.Target) *
            Matrix3d.Displacement(view.Target - Point3d.Origin) *
            Matrix3d.PlaneToWorld(view.ViewDirection);
        wcsToDcs = wcsToDcs.Inverse();
        var points = corners
            .Select(point => point.TransformBy(wcsToDcs))
            .ToArray();
        var minX = points.Min(point => point.X);
        var minY = points.Min(point => point.Y);
        var maxX = points.Max(point => point.X);
        var maxY = points.Max(point => point.Y);
        var width = Math.Max(maxX - minX, 1e-6);
        var height = Math.Max(maxY - minY, 1e-6);
        return new Extents2d(
            minX - width * MarginRatio,
            minY - height * MarginRatio,
            maxX + width * MarginRatio,
            maxY + height * MarginRatio);
    }

    private static string ResolvePdfDevice(StringCollection devices)
    {
        var names = devices.Cast<string>().ToArray();
        return names.FirstOrDefault(name =>
                   name.Equals(
                       "ZWCAD PDF(High Quality Print).pc5",
                       StringComparison.OrdinalIgnoreCase))
               ?? names.FirstOrDefault(name =>
                   name.Equals(
                       "DWG to PDF.pc5",
                       StringComparison.OrdinalIgnoreCase))
               ?? names.FirstOrDefault(name =>
                   name.IndexOf(
                       "PDF",
                       StringComparison.OrdinalIgnoreCase) >= 0)
               ?? throw new InvalidOperationException(
                   "No ZWCAD PDF plot device is installed.");
    }

    private static string ResolveMedia(StringCollection mediaNames)
    {
        var names = mediaNames.Cast<string>().ToArray();
        return names.FirstOrDefault(name =>
                   name.IndexOf("A3", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   name.IndexOf(
                       "full_bleed",
                       StringComparison.OrdinalIgnoreCase) >= 0)
               ?? names.FirstOrDefault(name =>
                   name.IndexOf("A3", StringComparison.OrdinalIgnoreCase) >= 0)
               ?? names.FirstOrDefault(name =>
                   name.IndexOf("A4", StringComparison.OrdinalIgnoreCase) >= 0)
               ?? names.FirstOrDefault()
               ?? throw new InvalidOperationException(
                   "The selected PDF plot device exposes no paper sizes.");
    }

    private static PlotRotation ChooseRotation(
        PlotSettings settings,
        Extents2d window)
    {
        var windowLandscape =
            window.MaxPoint.X - window.MinPoint.X >=
            window.MaxPoint.Y - window.MinPoint.Y;
        var paperLandscape =
            settings.PlotPaperSize.X >= settings.PlotPaperSize.Y;
        return windowLandscape == paperLandscape
            ? PlotRotation.Degrees000
            : PlotRotation.Degrees090;
    }
}

internal sealed class PdfPlotCapture
{
    public PdfPlotCapture(
        string path,
        byte[] bytes,
        string device,
        string media,
        Extents2d window)
    {
        Path = path;
        Bytes = bytes;
        Device = device;
        Media = media;
        Window = window;
    }

    public string Path { get; }

    public byte[] Bytes { get; }

    public string Device { get; }

    public string Media { get; }

    public Extents2d Window { get; }
}

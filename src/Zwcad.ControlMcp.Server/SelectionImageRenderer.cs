using PDFtoImage;

namespace Zwcad.ControlMcp.Server;

internal static class SelectionImageRenderer
{
    private const int RenderDpi = 150;

    public static SelectionImageCapture Render(string pdfPath, int dpi = RenderDpi)
    {
        if (!File.Exists(pdfPath))
        {
            throw new FileNotFoundException(
                "The native selection PDF does not exist.",
                pdfPath);
        }

        var outputPath = Path.ChangeExtension(pdfPath, ".png");
        var pdfBytes = File.ReadAllBytes(pdfPath);
        Conversion.SavePng(
            outputPath,
            pdfBytes,
            0,
            null,
            new RenderOptions
            {
                Dpi = dpi,
                UseTiling = true
            });

        var pngBytes = File.ReadAllBytes(outputPath);
        var (width, height) = ReadPngDimensions(pngBytes);
        return new SelectionImageCapture(
            outputPath,
            pngBytes,
            width,
            height,
            RenderDpi);
    }

    internal static (int Width, int Height) ReadPngDimensions(byte[] bytes)
    {
        if (bytes.Length < 24 ||
            bytes[0] != 0x89 ||
            bytes[1] != (byte)'P' ||
            bytes[2] != (byte)'N' ||
            bytes[3] != (byte)'G' ||
            bytes[4] != 0x0D ||
            bytes[5] != 0x0A ||
            bytes[6] != 0x1A ||
            bytes[7] != 0x0A)
        {
            throw new InvalidDataException(
                "The rendered selection image is not a valid PNG.");
        }

        var width = ReadBigEndianInt32(bytes, 16);
        var height = ReadBigEndianInt32(bytes, 20);
        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException(
                "The rendered selection PNG has invalid dimensions.");
        }

        return (width, height);
    }

    private static int ReadBigEndianInt32(byte[] bytes, int offset) =>
        (bytes[offset] << 24) |
        (bytes[offset + 1] << 16) |
        (bytes[offset + 2] << 8) |
        bytes[offset + 3];
}

internal sealed class SelectionImageCapture
{
    public SelectionImageCapture(
        string path,
        byte[] bytes,
        int width,
        int height,
        int dpi)
    {
        Path = path;
        Bytes = bytes;
        Width = width;
        Height = height;
        Dpi = dpi;
    }

    public string Path { get; }

    public byte[] Bytes { get; }

    public int Width { get; }

    public int Height { get; }

    public int Dpi { get; }
}

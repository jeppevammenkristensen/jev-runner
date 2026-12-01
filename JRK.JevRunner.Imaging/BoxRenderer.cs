using System.IO.Abstractions;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Drawing;
using Meziantou.Framework.Imaging.Formats;
using TruePath;
// ReSharper disable AccessToDisposedClosure

namespace JRK.JevRunner.Imaging;

/// <summary>Draws Jev bounding boxes on images and returns the annotated images as PNG bytes.</summary>
public sealed class BoxRenderer
{
    /// <summary>
    /// Provides read access to source images without modifying the original files.
    /// </summary>
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates a renderer using the local file system.</summary>
    public BoxRenderer() : this(new FileSystem())
    {
    }

    /// <summary>Creates a renderer using the supplied file system to read source images.</summary>
    /// <param name="fileSystem">The file system providing the source image streams.</param>
    public BoxRenderer(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        _fileSystem = fileSystem;
    }

    /// <summary>Draws outlines around the supplied bounding boxes without modifying the source file.</summary>
    /// <param name="filePath">The image whose pixel layout matches the image submitted to Jev.</param>
    /// <param name="boxAnswer">One normalized box answer or a repeatable collection of answers returned by Jev.</param>
    /// <param name="color">The outline color, or null to use red.</param>
    /// <param name="strokeWidth">The positive outline width in pixels.</param>
    /// <returns>A PNG-encoded image with the original dimensions and the box outlines.</returns>
    /// <remarks>No resizing or EXIF orientation correction is applied. Confidence does not affect rendering.
    /// The stroke is centered on the box edges and clipped at the image boundary.
    /// All boxes share the same style and are enumerated for validation before drawing.
    /// An empty collection produces a PNG without outlines.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">Edges are not finite fractions between zero and one,
    /// are not ordered, or the stroke width is not positive and finite.</exception>
    /// <exception cref="InvalidDataException">The source cannot be decoded as an image.</exception>
    public byte[] DrawBox(AbsolutePath filePath, AppliedBox boxAnswer, Rgba32? color = null, float strokeWidth = 3f)
    {
#pragma warning disable CA2264
        ArgumentNullException.ThrowIfNull(boxAnswer);
#pragma warning restore CA2264

        ValidateBox(boxAnswer);
        if (!float.IsFinite(strokeWidth) || strokeWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(strokeWidth), "Stroke width must be positive and finite.");
        
        using var input = filePath.OpenRead(_fileSystem);
        var pen = new Pen(color ?? Colors.Red, strokeWidth);
        
        using var image = Image.Load(input);
        var frame = image.Frames[0];

        frame.Draw(canvas =>
        {
            foreach (var box in boxAnswer.GetAll())
            {
                var rectangle = RectangleD.FromLTRB(
                    box.Left * image.Width, box.Top * image.Height, box.Right * image.Width, box.Bottom * frame.Height);
                canvas.StrokeRectangle(pen, rectangle);
            }
        });
        
        return GenerateBytesFromFrame(filePath, image, frame);
    }

    private static byte[] GenerateBytesFromFrame(AbsolutePath filePath, Image image,ImageFrame frame)
    {
        using var output = new MemoryStream();

        var encoder = image.Metadata.SourceFormat switch
        {
            ImageFormat.Png => new PngEncoder(),
            ImageFormat.Jpeg => new JpegEncoder(),
            _ => ImageEncoder.FromFileExtension(filePath.GetExtensionWithDot())
        };
       
        frame.Save(output, encoder);
        return output.ToArray();
    }

    /// <summary>Rejects non-normalized or empty boxes before accessing the source image.</summary>
    private static void ValidateBox(AppliedBox boxAnswer)
    {
        foreach (var box in boxAnswer.GetAll())
        {
            if (!IsFraction(box.Top) || !IsFraction(box.Bottom) ||
                !IsFraction(box.Left) || !IsFraction(box.Right) ||
                box.Top >= box.Bottom || box.Left >= box.Right)
            {
                throw new ArgumentOutOfRangeException(nameof(box),
                    "Box edges must be finite values between zero and one, with top < bottom and left < right.");
            }
        }
    }

    /// <summary>Checks whether an edge is a finite normalized image coordinate.</summary>
    private static bool IsFraction(double value) => double.IsFinite(value) && value is >= 0 and <= 1;
}

using System;
using System.IO;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using JRK.JevRunner.Imaging;
using JRK.JevRunner.Responses;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Formats;
using TruePath;
using Xunit;

namespace JRK.JevRunner.Tests;

/// <summary>Verifies bounding-box rendering and validation without reading or writing real files.</summary>
public class BoxRendererTest
{
    /// <summary>
    /// Verifies that rendering preserves the source format, dimensions, and bytes while placing the outline correctly.
    /// </summary>
    /// <param name="format">The format of the source image and expected output.</param>
    [Theory]
    [InlineData(ImageFormat.Png)]
    [InlineData(ImageFormat.Jpeg)]
    public void DrawBox_ValidImage_DrawsNormalizedRectangleAndPreservesSource(ImageFormat format)
    {
        var fileSystem = new MockFileSystem();
        var path = AbsolutePath.Create("C:/images/source.image");
        var original = CreateImage(format);
        fileSystem.AddFile(path.ToString(), new MockFileData(original));
        var renderer = new BoxRenderer(fileSystem);

        var result = renderer.DrawBox(path, new BoxAnswer(0.25, 0.75, 0.25, 0.75, 0.9));

        Assert.Equal(format, Image.DetectFormat(result));
        using var rendered = Image.Load<Rgba32>(result);
        var frame = rendered.Frames[0];
        Assert.Equal(120, frame.Width);
        Assert.Equal(80, frame.Height);
        AssertOutlinePixel(format, frame[30, 40]);
        AssertOutlinePixel(format, frame[90, 40]);
        AssertOutlinePixel(format, frame[60, 20]);
        AssertOutlinePixel(format, frame[60, 60]);
        AssertBackgroundPixel(format, frame[60, 40]);
        AssertBackgroundPixel(format, frame[5, 5]);
        Assert.Equal(original, path.ReadAllBytes(fileSystem));
        Assert.Single(fileSystem.AllFiles);
    }

    /// <summary>Callers can customize the outline color and thickness without filling its interior.</summary>
    [Fact]
    public void DrawBox_CustomStyle_UsesRequestedColorAndWidth()
    {
        var fileSystem = new MockFileSystem();
        var path = AbsolutePath.Create("C:/images/source.png");
        fileSystem.AddFile(path.ToString(), new MockFileData(CreateImage(ImageFormat.Png)));

        var result = new BoxRenderer(fileSystem).DrawBox(
            path, new BoxAnswer(0.25, 0.75, 0.25, 0.75, 0), Colors.Blue, 6);

        using var rendered = Image.Load<Rgba32>(result);
        var frame = rendered.Frames[0];
        Assert.Equal(Colors.Blue, frame[32, 40]);
        Assert.Equal(Colors.White, frame[36, 40]);
        Assert.Equal(Colors.White, frame[60, 40]);
    }

    /// <summary>Boxes spanning the full image retain visible outlines along each image boundary.</summary>
    [Fact]
    public void DrawBox_FullImageBox_DrawsClippedBoundaryStroke()
    {
        var fileSystem = new MockFileSystem();
        var path = AbsolutePath.Create("C:/images/source.png");
        fileSystem.AddFile(path.ToString(), new MockFileData(CreateImage(ImageFormat.Png)));

        var result = new BoxRenderer(fileSystem).DrawBox(path, new BoxAnswer(0, 1, 0, 1, 1), strokeWidth: 4);

        using var rendered = Image.Load<Rgba32>(result);
        var frame = rendered.Frames[0];
        Assert.Equal(Colors.Red, frame[0, 40]);
        Assert.Equal(Colors.Red, frame[119, 40]);
        Assert.Equal(Colors.Red, frame[60, 0]);
        Assert.Equal(Colors.Red, frame[60, 79]);
    }

    /// <summary>Invalid edges are rejected before trying to open the source file.</summary>
    [Theory]
    [InlineData(-0.1, 1, 0, 1)]
    [InlineData(0, 1.1, 0, 1)]
    [InlineData(0, 1, -0.1, 1)]
    [InlineData(0, 1, 0, 1.1)]
    [InlineData(0.5, 0.5, 0, 1)]
    [InlineData(0.75, 0.25, 0, 1)]
    [InlineData(0, 1, 0.5, 0.5)]
    [InlineData(0, 1, 0.75, 0.25)]
    [InlineData(double.NaN, 1, 0, 1)]
    [InlineData(0, double.PositiveInfinity, 0, 1)]
    [InlineData(0, 1, double.NegativeInfinity, 1)]
    [InlineData(0, 1, 0, double.NaN)]
    public void DrawBox_InvalidBox_Throws(double top, double bottom, double left, double right)
    {
        var renderer = new BoxRenderer(new MockFileSystem());

        Assert.Throws<ArgumentOutOfRangeException>(() => renderer.DrawBox(
            AbsolutePath.Create("C:/images/missing.png"), new BoxAnswer(top, bottom, left, right, 0.9)));
    }

    /// <summary>Nonpositive and nonfinite stroke widths are rejected before reading an image.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void DrawBox_InvalidStrokeWidth_Throws(float strokeWidth)
    {
        var renderer = new BoxRenderer(new MockFileSystem());

        Assert.Throws<ArgumentOutOfRangeException>(() => renderer.DrawBox(
            AbsolutePath.Create("C:/images/missing.png"), new BoxAnswer(0, 1, 0, 1, 1), strokeWidth: strokeWidth));
    }

    /// <summary>A missing source file retains the file system's missing-file exception.</summary>
    [Fact]
    public void DrawBox_MissingImage_Throws()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(AbsolutePath.Create("C:/images").ToString());
        var renderer = new BoxRenderer(fileSystem);

        Assert.Throws<FileNotFoundException>(() => renderer.DrawBox(
            AbsolutePath.Create("C:/images/missing.png"), new BoxAnswer(0, 1, 0, 1, 1)));
    }

    /// <summary>Unrecognized source bytes surface the decoder's format error.</summary>
    [Fact]
    public void DrawBox_InvalidImage_Throws()
    {
        var fileSystem = new MockFileSystem();
        var path = AbsolutePath.Create("C:/images/invalid.png");
        fileSystem.AddFile(path.ToString(), new MockFileData("not an image"));

        Assert.Throws<UnknownImageFormatException>(() => new BoxRenderer(fileSystem).DrawBox(
            path, new BoxAnswer(0, 1, 0, 1, 1)));
    }

    /// <summary>A renderer requires a file system for its image input.</summary>
    [Fact]
    public void Constructor_NullFileSystem_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new BoxRenderer(null!));

    /// <summary>
    /// Requires exact red for PNG and a distinctly red pixel after lossy JPEG encoding.
    /// </summary>
    /// <param name="format">The output format that determines the color tolerance.</param>
    /// <param name="pixel">A decoded pixel on the expected outline.</param>
    private static void AssertOutlinePixel(ImageFormat format, Rgba32 pixel)
    {
        if (format == ImageFormat.Jpeg)
        {
            Assert.True(pixel.R >= 150 && pixel.R - pixel.G >= 55 && pixel.R - pixel.B >= 55,
                $"Expected a red outline, got {pixel.ToHexString()}.");
            return;
        }

        Assert.Equal(Colors.Red, pixel);
    }

    /// <summary>
    /// Requires exact white for PNG and near-white for JPEG at points away from the outline.
    /// </summary>
    /// <param name="format">The output format that determines the color tolerance.</param>
    /// <param name="pixel">A decoded pixel expected to retain the white background.</param>
    private static void AssertBackgroundPixel(ImageFormat format, Rgba32 pixel)
    {
        if (format == ImageFormat.Jpeg)
        {
            Assert.True(pixel.R >= 235 && pixel.G >= 235 && pixel.B >= 235,
                $"Expected a near-white background, got {pixel.ToHexString()}.");
            return;
        }

        Assert.Equal(Colors.White, pixel);
    }

    /// <summary>Creates a white non-square source image for coordinate and output-format assertions.</summary>
    /// <param name="format">The format to encode the source image in.</param>
    private static byte[] CreateImage(ImageFormat format)
    {
        using var image = new Image<Rgba32>(120, 80, Colors.White);
        using var stream = new MemoryStream();
        image.Save(stream, ImageEncoder.Create(format));
        return stream.ToArray();
    }
}
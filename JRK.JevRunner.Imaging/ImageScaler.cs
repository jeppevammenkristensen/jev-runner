using System.IO.Abstractions;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Formats;
using TruePath;
using ResizeOptions = Meziantou.Framework.Imaging.ResizeOptions;

namespace JRK.JevRunner.Imaging;

/// <summary>Scales images proportionally in one direction and returns PNG bytes without changing source files.</summary>
/// <remarks>These operations do not validate API requirements, crop, pad, or apply EXIF orientation.
/// Extreme aspect ratios may leave the other dimension outside the API limits.</remarks>
public sealed class ImageScaler
{
    /// <summary>
    /// Provides read access to the source images used for proportional scaling.
    /// </summary>
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates a scaler using the local file system.</summary>
    public ImageScaler() : this(new FileSystem())
    {
    }

    /// <summary>Creates a scaler using injectable file access.</summary>
    public ImageScaler(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        _fileSystem = fileSystem;
    }

    /// <summary>Enlarges the image until its shorter side reaches the minimum, using the same scale for both axes.</summary>
    /// <param name="filePath">The source image, which is never overwritten.</param>
    /// <param name="minimumDimension">The desired minimum side length; defaults to 280 pixels.</param>
    /// <returns>PNG bytes. Images already meeting the minimum retain their dimensions.</returns>
    /// <remarks>The other side is rounded up to a whole pixel. An oversized result is returned without
    /// an API-validation exception. This method never downscales.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The target side length is not positive.</exception>
    /// <exception cref="InvalidDataException">The source cannot be decoded as an image.</exception>
    public byte[] Upscale(AbsolutePath filePath, int minimumDimension = ImageValidator.MinimumDimension) =>
        Scale(filePath, minimumDimension, upscale: true);

    /// <summary>Shrinks the image until its longer side reaches the maximum, using the same scale for both axes.</summary>
    /// <param name="filePath">The source image, which is never overwritten.</param>
    /// <param name="maximumDimension">The desired maximum side length; defaults to 1568 pixels.</param>
    /// <returns>PNG bytes. Images already meeting the maximum retain their dimensions.</returns>
    /// <remarks>The other side is rounded down to a whole pixel, with a minimum of one pixel.
    /// An undersized result is returned without an API-validation exception. This method never upscales.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The target side length is not positive.</exception>
    /// <exception cref="InvalidDataException">The source cannot be decoded as an image.</exception>
    public byte[] Downscale(AbsolutePath filePath, int maximumDimension = ImageValidator.MaximumDimension) =>
        Scale(filePath, maximumDimension, upscale: false);

    /// <summary>Selects the constraining axis, computes proportional integer dimensions, and encodes the result.</summary>
    private byte[] Scale(AbsolutePath filePath, int target, bool upscale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target);
        using var input = filePath.OpenRead(_fileSystem);
        using var image = Decode(input);
        
        var side = upscale ? Math.Min(image.Width, image.Height) : Math.Max(image.Width, image.Height);
        var needsScaling = upscale ? side < target : side > target;
        if (!needsScaling)
            return Encode(image);

        var width = ScaleDimension(image.Width, target, side, upscale);
        var height = ScaleDimension(image.Height, target, side, upscale);
        
        image.Resize(new ResizeOptions(width, height)
        {
            Mode = ResizeMode.Stretch,
            Filter = ResamplingFilter.MitchellNetravali
        });
        
        return Encode(image);
    }

    /// <summary>Uses exact rational arithmetic to round in the scaling direction without floating-point drift.</summary>
    private static int ScaleDimension(int dimension, int target, int side, bool upscale)
    {
        var numerator = (long) dimension * target;
        var rounded = upscale ? (numerator + side - 1) / side : numerator / side;
        return checked((int) Math.Max(1, rounded));
    }

    /// <summary>Decodes the source and translates image errors without masking file I/O errors.</summary>
    /// <param name="input">The open source stream.</param>
    private static Image Decode(Stream input)
    {
        try
        {
            return Image.Load(input);
        }
        catch (ImageException exception)
        {
            throw new InvalidDataException("The source file could not be decoded as an image.", exception);
        }
    }

    /// <summary>Encodes an image as PNG, including when no resizing was needed.</summary>
    /// <param name="image">The image to encode.</param>
    private static byte[] Encode(Image image)
    {
        using var output = new MemoryStream();
        image.Save(output, new PngEncoder());
        return output.ToArray();
    }
}

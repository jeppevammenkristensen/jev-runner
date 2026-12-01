using System.IO.Abstractions;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Metadata;
using TruePath;

namespace JRK.JevRunner.Imaging;

/// <summary>Checks image files against TypeSafe's per-image upload requirements without modifying them.</summary>
/// <remarks>Inspects actual contents independently of the filename. Request body size, processed-image
/// size, expanded references, and model context limits require separate request-level checks.
/// Pixel orientation cannot be inferred visually; non-default EXIF orientation is rejected instead.</remarks>
public sealed class ImageValidator
{
    /// <summary>Inclusive minimum width and height in pixels.</summary>
    public const int MinimumDimension = 280;

    /// <summary>Inclusive maximum width and height in pixels.</summary>
    public const int MaximumDimension = 1568;

    /// <summary>Inclusive maximum encoded file size before base64 conversion: 16 MiB.</summary>
    public const long MaximumFileSizeBytes = 16L * 1024 * 1024;

    /// <summary>
    /// Provides file streams for inspecting image contents, size, and dimensions.
    /// </summary>
    private readonly IFileSystem _fileSystem;

    /// <summary>Creates a validator using the local file system.</summary>
    public ImageValidator() : this(new FileSystem())
    {
    }

    /// <summary>Creates a validator using injectable file access.</summary>
    public ImageValidator(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        _fileSystem = fileSystem;
    }
   
    /// <summary>Detects PNG/JPEG contents, checks size and dimensions, and decodes the image.</summary>
    /// <returns>A valid case containing detected properties and encoded bytes, or an invalid case
    /// containing validation failures. Invalid contents do not throw.</returns>
    /// <remarks>Animated PNGs, including single-frame APNGs, are rejected. Progressive JPEG is not
    /// rejected: baseline JPEG is a recommendation, not a hard format requirement.
    /// A suitable filename extension is still needed when using AddImageAsset.</remarks>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="UnauthorizedAccessException">File access is denied.</exception>
    public ImageValidationResult Validate(AbsolutePath filePath)
    {
        // Never retain a previous image's suggestion when the next validation fails early or throws.
        
        using var input = filePath.OpenRead(_fileSystem);
        var length = input.Length;
        if (length > MaximumFileSizeBytes)
            return new InvalidImageResult([new ImageSizeExceededError(MaximumFileSizeBytes)]);

        
        var bytes = new byte[checked((int) length)];
        input.ReadExactly(bytes);
        Image image;
        try
        {
            image = Image.Load(bytes);
        }
        catch (ImageException e)
        {
            return new InvalidImageResult([e.Message]);
        }

        using var decoded = image;
        var format = decoded.Metadata.SourceFormat switch
        {
            ImageFormat.Png => "png",
            ImageFormat.Jpeg => "jpg",
            _ => null
        };
        
        if (format is null)
            return new InvalidImageResult([new NotASupportedImageError()]);

        var errors = new List<ImageValidationError>();

        
        errors.AddRange(ImageDimensionError.GetErrors(decoded.Width, decoded.Height, MinimumDimension, MaximumDimension));
        
        // Per-axis bounds also enforce the documented total-pixel bounds.
        if (decoded.Metadata.SourceFormat == ImageFormat.Png)
            ValidateStillPng(decoded, errors);
        
        if (decoded.Metadata.Orientation != ExifOrientation.TopLeft)
            errors.Add("Apply EXIF orientation to the pixels and reset orientation before uploading.");
        
        return errors.Count > 0 ? new InvalidImageResult(errors.ToArray()) : new ValidImageResult(format, decoded.Width, decoded.Height, length, bytes);
    }

    /// <summary>Rejects PNG animations, including single-frame APNGs.</summary>
    /// <param name="image">The decoded PNG.</param>
    /// <param name="errors">The validation errors to append to.</param>
    private static void ValidateStillPng(Image image, List<ImageValidationError> errors)
    {
        if (image.IsAnimated)
            errors.Add("Animated PNG (APNG) images are not supported; export a still frame.");
    }
}

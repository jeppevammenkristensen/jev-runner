using System.IO.Abstractions;
using JRK.JevRunner.Infrastructure;
using JRK.JevRunner.Requests;
using TruePath;

namespace JRK.JevRunner.Imaging;

/// <summary>Prepares image files for asset-backed state, optionally resizing them before registration.</summary>
public static class AssetImageExtensions
{
    extension<TAssetState>(TAssetState state) where TAssetState : AssetState
    {
        /// <summary>
        /// Validates an image and throws an exception if it's invalid and otherwise add it as an ImageAssert
        /// </summary>
        /// <param name="stateName">The name added to the state</param>
        /// <param name="assetName">The asset name used in assets</param>
        /// <param name="path">The path to the file</param>
        /// <param name="token">Cancellation</param>
        /// <param name="fileSystem">optional filesystem will use default if null</param>
        /// <returns>A modified AssetStat</returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<TAssetState> AddImageWithValidation(string stateName, string assetName, AbsolutePath path,
            CancellationToken token = default, IFileSystem? fileSystem = null)
        {
            fileSystem ??= new FileSystem();
            
            ImageValidator imageValidator = new ImageValidator(fileSystem);
            var validationResult = imageValidator.Validate(path);
            token.ThrowIfCancellationRequested();
            
            switch (validationResult)
            {
                case InvalidImageResult invalidImageResult:
                    ThrowHelper.Throw(invalidImageResult);
                    break;
                case ValidImageResult validImageResult:
                {
                    await using var input = path.OpenRead(fileSystem);
                    using var buffer = new MemoryStream();
                    await input.CopyToAsync(buffer, token);
                    var bytes = buffer.ToArray();
                    var format = validImageResult.Format;
                    
                    state.AddAsset(stateName, new ImageAsset(assetName, format ?? throw new InvalidOperationException("The image format could not be detected."), bytes));
                    
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(validationResult));
            }
            
            return state;

        }
        
        /// <summary>
        /// Validates an image, attempts a suggested resize when invalid, and registers its bytes in the state.
        /// </summary>
        /// <param name="stateName">The state field containing the asset reference.</param>
        /// <param name="assetName">The reference identifying the image in the request's assets map.</param>
        /// <param name="path">The source image, which is never modified.</param>
        /// <param name="token">Checks for cancellation after validation, before creating or resizing the asset.</param>
        /// <param name="fileSystem">Optional file access used for validation, loading, and resizing.</param>
        /// <returns>The same state instance.</returns>
        /// <remarks>Unchanged images retain their detected format and bytes. Resized images are encoded as PNG.
        /// A single resize is attempted without revalidating its output; scaling suggestions consider only
        /// dimension violations. File access and scaling failures propagate without registering an asset.</remarks>
        public TAssetState AddImageAssetWithAutoAdjustment(StateReference stateName, string assetName, AbsolutePath path,
            CancellationToken token = default, IFileSystem? fileSystem = null)
        {
            fileSystem ??= new FileSystem();
            
            ImageValidator imageValidator = new ImageValidator(fileSystem);
            var validationResult = imageValidator.Validate(path);
            token.ThrowIfCancellationRequested();

            Byte[] bytes = [];
            string format = string.Empty;

            Asset? asset = null;

            if (validationResult is ValidImageResult valid)
            {
                asset = new FilePathAsset(path, fileSystem)
                    .WithAssetName(assetName).WithFormat(valid.Format);
            }
            else if (validationResult is InvalidImageResult invalidImageResult)
            {
                var suggestedScaling = invalidImageResult.SuggestedScaling;
                var filePathAsset = new FilePathAsset(path, fileSystem);
                if (suggestedScaling == ImageSuggestedScaling.Upscale)
                {
                    ImageScaler scaler = new ImageScaler(fileSystem);
                    asset = new ByteArrayAsset(scaler.Upscale(path), filePathAsset.Name, path.WithExtension("png").FileName, filePathAsset.AssetName, "png");
                }
                else if (suggestedScaling == ImageSuggestedScaling.Downscale)
                {
                    ImageScaler scaler = new ImageScaler(fileSystem);
                    asset = new ByteArrayAsset(scaler.Downscale(path),filePathAsset.Name, path.WithExtension("png").FileName, filePathAsset.AssetName, "png");
                }
                else
                {
                    ThrowHelper.Throw(invalidImageResult);
                }
            }

            if (asset == null)
            {
                throw new InvalidOperationException("The image format could not be detected.");
            }
            
            
            state.AddAsset(stateName, asset.Value);
            return state;

        }
    }
}

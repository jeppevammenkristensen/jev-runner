# Changelog

## [Unreleased]

## [0.10.0] - 2026-12-18

### Added

- Jev 1.16.0 long-term support model: pin it with `JevModel.Version1_16_0`. Strict validation recognizes it, including for Box questions, and the default remains `jev-latest`.
- Debug logging reports the configured System One endpoint before sending each request, including the path and query string of a custom endpoint.
- `Instruction` and `InstructionWithState<TState>` compose reusable instructions with `GetInstructionPath`, `GetStatePath`, and `FormatInstruction` for automatic backtick quoting.
- Typed `StateExtensions.GetPath` selectors build property and constant array paths without evaluating the selector, including root arrays.
- `QuestionDefinition` factories create Noul, Box, Choice, and Score definitions, with interpolation-preserving `*Interpolated` variants.

### Changed

- JEV100 also suggests targeting `FormattableString`; its code fix is unchanged.
- The analyzer NuGet package uses the shared JevRunner icon.
- Repository test commands use Microsoft.Testing.Platform.
- **Breaking:** Removed logger and logger factory overloads from `JevRunner.Init` and `JevRunner.InitFromEnvironmentVariable`. Chain `.WithLogger(logger)` or `.WithLoggerFactory(factory)` after initialization.

## [0.8.0] - 2026-11-17

### Added

- Runner initialization overloads accepting `ILoggerFactory` or `ILogger<JevRunner>`, with no-op logging when null, and environment-variable initialization using `JEV_TOKEN` by default or a custom variable name. Missing variables throw `InvalidOperationException`; invalid API keys retain constructor validation.
- `IJevQueryProcessRequestBeforeExecution` enables source generation without `[JevQuery]`. Generated execution invokes the hook once after adding questions and immediately before calling the runner, using the returned request. Explicit implementations and inherited interfaces are supported; `GetRequest()` alone does not invoke the hook, and hook failures prevent runner execution.
- Debug-level outgoing header diagnostics include client defaults, request overrides, and content headers. Credential headers and occurrences of the configured API key in other header values are redacted before logging; actual outgoing headers are unchanged. Headers added later by handlers or the transport are not included.
- Regression tests for initialization overloads, invalid and missing keys, query discovery and preprocessing, cancellation forwarding, header diagnostics, credential redaction, and disabled debug logging.
- Multipart image uploads through `IImageStreamAsset`, with `FilePathAsset` for deferred file reads and `ByteArrayAsset` for in-memory bytes. The JSON `request` part precedes binary image parts; inline `ImageAsset` values can coexist with multipart assets. Opened upload streams are disposed with the request content.
- `AssetAndStateReference`, `AssetState.AddAssetStateAndReference(...)`, and `AbsolutePath.CreateAssetWithAdjustments(...)` for preparing and registering images independently. `Asset.ReadAsBytes()` reads either inline or stream-backed images.
- Generated queries automatically register non-null `AssetAndStateReference` properties before constructing the request. Identical registrations are reused; conflicts throw. `JEV007` warns when the declared `State` type does not inherit from `AssetState`.
- Preserved interpolations quote `AssetAndStateReference` using its state reference. Regression coverage includes multipart payloads, stream disposal, asset byte reading, image preparation, and generated asset registration.

### Changed

- **Breaking:** `Request.Execute(apiKey, ...)` accepts `ILoggerFactory` instead of `ILogger<JevRunner>`. Pass a factory, or create a runner with `JevRunner.Init(apiKey, logger)` and call `runner.Execute(request, cancellationToken)`.
- Playground demonstrates enabling long context through the query preprocessing hook.
- Added XML parameter documentation for the generator's query candidates and question mappings.
- **Breaking:** `AddImageAsset` now requires a `base64Encode` argument and returns `ValueTask<TAssetState>`. Pass `true` for inline Base64 or `false` for file-backed multipart upload. The file-backed branch generates its own asset reference rather than using the supplied `assetName`.
- **Breaking:** `AddImageAssetWithAutoAdjustment` is synchronous; remove `await`. Unchanged images remain file-backed, while resized images use byte-backed PNG assets. `Asset.Name` is now `Asset.AssetName`; stream assets use `Name` separately for the multipart field.
- Expanded XML API documentation and made non-exhaustive switch expressions (`CS8509`) build errors.

### Fixed

- Existing `JEV100` and `JEV101` analyzers now recognize `AssetAndStateReference`, derived records, and generic constraints, reusing the interpolation-preservation and redundant-backtick code fixes.
- Serialize request JSON once and send it directly as UTF-8 JSON, including inside multipart requests, instead of serializing the payload again as a JSON string. Debug request logging uses that same JSON with literal backtick references rather than Unicode-escaped backticks.

## [0.7.1]

### Added

- Automatically installed usage analyzers and IDE code fixes through the core package dependency on `JRK.JevRunner.Analyzers`: `JEV100` detects state interpolations that lose automatic backtick quoting, and `JEV101` detects redundant explicit backticks in preserved interpolations. An explicit analyzer package reference is optional.
- `Escape.Interpolated(FormattableString)` returns a string while automatically backtick-quoting `IBackTick` arguments, including `StateReference` and `StatePath`. Ordinary arguments retain normal formatting.
- Explicit analyzer and code-fix project references enable local development diagnostics in Playground and JRK.JevRunner.Image. Image NuGet consumers receive tooling through the core dependency without duplicate assemblies or tooling runtime dependencies.

### Fixed

- Only the analyzer NuGet package owns usage-analyzer and code-fix DLLs; core embeds only its source generator. Direct and transitive analyzer package references resolve to the same package instead of separate embedded copies.
- Usage analysis follows generic constraint chains, including marker interfaces inherited through class constraints.
- The interpolation code fix starts with a root-qualified helper call and simplifies it where safe, preserving correct binding when local names shadow `Escape` or `JRK`.

## [0.7.0]

### Added

- Request-scoped long context through `Request.LongContextEnabled` and chainable `EnableLongContext()`, sending `TypeSafe-Danger-Zone-Long-Context: true`. Disabled by default. Context beyond the default 64 KB is slower and less accurate; enable only when needed.
- `Request.StrictValidation`, defaulting to `false`: unknown model identifiers and Box questions with `jev-1.13.0` log a warning and proceed. When enabled, either condition throws `InvalidOperationException` before HTTP. The bundled known-version list may lag the API and does not replace server validation.
- `JevVersions` model identifier constants and `Versions` known-version list; `JevModel.IsLatest`, `IsPreview`, `IsKnownVersion`, and `IsVersion(version)` inspection helpers.
- Request inspection helpers `HasBoxQuestion` and `HasImages`.
- `StateReference` and `StatePath` identify state fields and paths for automatic backtick quoting in `FormattableString` instructions. `JevMessage` accepts these instructions, and `FormattableString.Escaped` formats them while preserving ordinary arguments.
- `AssetState.ToStateJson()` merges public readable properties on derived state classes with dictionary entries, honors JSON property naming and ignore attributes, and rejects duplicate JSON member names.
- Unit tests cover request feature helpers, model classification, automatic model selection, strict and warning-only validation, structured failure logging, and independent request-scoped danger-zone headers.

### Changed

- Automatic model selection now always uses `JevModel.Latest`, including Box requests and questions added after construction. Explicit model choices remain unchanged; Box questions require `jev-1.14.0` or later.
- Package version prefix is now `0.7.0`, retaining `dev-04` for Debug builds and no suffix for non-Debug builds.
- Updated README model selection, long-context cautions, validation guidance, and image asset construction examples.
- `AssetState.AddAsset`, `GetRequiredImageAsset`, and the image package's `AddImageAssetWithAutoAdjustment` now accept `StateReference` for state field names. Strings remain usable through implicit conversion, but empty names, whitespace, and backticks are rejected. `StatePath` applies the same text validation; neither type checks whether the referenced field exists.

### Fixed

- Request JSON now preserves derived `AssetState` properties alongside asset references, including asset state items in combined `JevMessage` content.

## [0.6.0]

### Added

- `AssetState.GetRequiredAsset(name)` and `GetRequiredImageAsset(name)` retrieve registered assets by state field name and throw `InvalidOperationException` when missing or, for image lookup, when the asset is not an image.
- `FileData` accepts image bytes or a `Base64String` and exposes both `Bytes` and `Base64` representations.
- Typed image validation errors: `NotASupportedImageError` for non-image, undecodable, or unsupported image contents, and `ImageSizeExceededError` exposing the maximum encoded file size. `ImageValidationError.GetErrorMessage()` supports both cases.
- `JevPrice` represents decimal prices per million input and output tokens, with the output rate defaulting to zero. `Usage.CalculateCost(price)` calculates the combined cost at those rates.
- `Usage.Zero` provides zero token counts. `Usage.Add(other)` returns independent input and output totals without changing either operand. `IEnumerable<Usage>.SumUsage()` aggregates usages and returns zero for an empty sequence.
- Unit coverage for usage pricing, addition, and aggregation, including zero values, independent token categories, counts beyond the 32-bit range, deferred sequences, and unchanged operands.

### Changed

- **Breaking:** `ImageAsset` now takes `FileData` instead of a base64 string. Pass bytes directly or wrap encoded strings in `new Base64String(value)`; read data through `asset.FileData.Bytes` or `asset.FileData.Base64`. `FromByteArray` is obsolete; use the constructor with bytes instead.
- `ImageValidator` now returns typed errors instead of strings for files exceeding 16 MiB and for non-image, undecodable, or unsupported image contents.
- **Breaking:** `ImageValidationResult` is now a union of `ValidImageResult` and `InvalidImageResult` rather than a record with shared metadata and errors. Pattern-match the result: valid results expose detected metadata and original encoded `Bytes`; invalid results expose `Errors` and `SuggestedScaling`. `IsValid` and `ThrowIfInvalid()` remain available on the union.
- **Breaking:** `Usage` is now a `readonly record struct` rather than a record class. It has value semantics and a zero-valued default. Update callers that rely on null, reference identity, or class constraints; use `Usage?` if an absent value is needed.
- Source-generated query `Execute` methods now accept `IJevRunner` instead of the concrete `JevRunner`, allowing interface-typed runners and alternative implementations while preserving cancellation-token forwarding and typed response wrappers.
- Package version prefix is now `0.6.0`, with `dev-04` for Debug builds and no suffix for non-Debug builds.

### Fixed

- Updated image asset, request serialization, and HTTP pipeline tests for the `FileData` API, resolving test project build errors.
- Undersized image width and height validation messages now report that the dimension is too small rather than too high.
- Source-generator tests now include `IJevRunner` in their independent runtime contract and verify execution through an interface-typed runner, including the generated signature, request and cancellation-token forwarding, and response wrapping.
- Corrected a typo in the typed response lookup test documentation.

## [0.5.0]

### Added

- `ImageAsset.FromByteArray(name, format, bytes)` creates an asset with standard padded base64 without line breaks or a data URI prefix. The supplied format must match the bytes; no conversion or validation is performed.
- `ImageValidationResult` exposes typed `ImageDimensionError` or string errors, `SuggestedScaling`, and `ThrowIfInvalid()`. `ImageValidationError.GetErrorMessage()` formats either error case; `ImageDimensionError.GetErrors()` checks both axes against inclusive custom bounds.
- Result-level `SuggestedScaling` reports `Upscale` for undersized dimensions, `Downscale` for oversized dimensions, `ScalingNotPossible` when both kinds occur, and `None` when there are no dimension errors. Suggestions ignore non-dimension errors and do not guarantee that a proportional resize satisfies both bounds.
- Experimental `AssetState.AddImageAssetWithAutoAdjustment` in the image package validates a file, attempts one suggested resize, and registers its bytes. Unchanged files retain their detected format and bytes; resized images become PNG. All file access uses the supplied file system. Adjusted output is not revalidated.
- `JRK.JevRunner.Image.ImageScaler.Upscale` and `Downscale` proportionally scale from the shorter or longer side respectively, defaulting to 280 and 1568 pixels. Return PNG bytes without modifying the source or rejecting results whose other dimension remains outside API limits; custom positive bounds and injectable file access are supported.
- `JRK.JevRunner.Image.ImageValidator` checks actual PNG/JPEG contents, inclusive 280–1568-pixel axis bounds, the 16 MiB file limit, PNG animation, EXIF orientation, and pixel decoding without modifying the file. Returns detected properties and validation errors, with injectable file access. Request-wide limits remain separate.
- Source-generated Box questions through `IBoxQuestionDefinition<T>` and `GenericBoxQuestionDefinition<T>`, including typed answer methods and response wrapper properties.
- Runtime Box questions through `BoxQuestionBuilder` and normalized `BoxAnswer` coordinates with confidence, accessible through `Response.GetRequiredBoxAnswer`.
- Optional `JRK.JevRunner.Image` package with a SkiaSharp `BoxRenderer` that reads an image through TruePath and an injectable file system, draws normalized `BoxAnswer` outlines, and returns PNG bytes without modifying the source. Its `AppliedBox` union accepts one answer or an enumerable of answers with shared color and stroke width.
- Experimental image support through request assets, with base64-encoded image data in the top-level `assets` map. Requests containing assets automatically send the `TypeSafe-Danger-Zone-Images: true` header.
- `AssetState` stores named asset references and collects their assets when constructing a request. Its asynchronous `AddImageAsset` helper reads an image from a TruePath `AbsolutePath`, with optional `IFileSystem` support, and base64-encodes its bytes.
- `JevKnownException.Content` exposes the API error response content through the nullable `ErrorContent` union.
- Known-error handling for HTTP 400, 413, 415, and 529, while retaining existing 509 handling.
- `AnswerExtensions` helpers `OnlyNoul()`, `OnlyChoice()`, `OnlyScoreAnswer()`, and `OnlyBoxAnswer()` filter answer sequences by type and return typed results.

### Changed

- Playground now uses automatic image adjustment for generated head and mustache queries, prints all named answers, and renders box answers with confidence of at least 0.65 without explicitly selecting a model.
- Image rendering uses preview C# union support and accepts multiple boxes in a single call.
- Error translation now asynchronously reads the HTTP response body. Tests have been updated for the asynchronous translator and expanded status-code coverage.
- Added XML documentation for asset state and image-file helpers, and README examples for image requests and API error handling.

### Fixed

- Requests constructed without an explicit model now re-evaluate model selection immediately before execution, so Box questions added after construction select `JevModel.Preview`; requests without Box questions use `JevModel.Latest`. Explicitly supplied models remain unchanged.
- Known HTTP exception messages retain the failure description and append any returned error content.
- Plain-text and malformed JSON error bodies now remain available as raw `ErrorContent` strings instead of throwing a JSON parsing exception and masking the HTTP failure.
- Rejecting a duplicate asset state field no longer replaces the previously registered asset.
- Updated the request-envelope test for the assets map and added regression coverage for image assets, file loading, generated image queries, request-scoped image headers, and error response content.

## [0.4.0]

### Added

- Source generator warning `JEV006` for value-tuple `State` and question instruction types in `[JevQuery]` queries. The warning explains that tuple element names are not preserved in JSON and recommends a record or anonymous object when meaningful names are needed.

### Fixed

- `JevMessage.Node` now serializes top-level value tuples using `JsonSerializerOptions.IncludeFields = true`, preserving their values instead of producing an empty JSON object (`{}`). This also applies to tuple state forwarded by generated `[JevQuery]` requests.
- Tuple fields use runtime names such as `Item1` and `Item2`; C# tuple element names are not preserved. Nested value tuples within a top-level value tuple are also serialized with these options. Other message types retain the default serialization options.

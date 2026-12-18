# Release notes

Track changes for the current release here as they are made. This log starts here;
earlier changes are intentionally not backfilled.

When publishing a release, replace `Unreleased` with its version and release date,
then add a new `Unreleased` section at the top. Remove empty categories from
published release notes.

## Unreleased

## 0.10.0 (2026-12-18)

### Added

- Pin TypeSafe’s long-term support model with `JevModel.Version1_16_0` (`jev-1.16.0`).
  Strict validation recognizes it for all supported question types, including Box.
  Requests without an explicit model still use `jev-latest`.
- Configure where Jev requests are sent with `JevRunner.WithEndpoint(...)`.
  The default remains `https://api.typesafe.ai/v1/systemone`. Opt in to the US-only
  endpoint with `JevEndpoints.UsOnlyEndpoint`, or supply a full custom URL as a
  `SystemOneEndpoint`. Read `runner.Endpoint` to inspect the active destination.
- Compose reusable Jev instructions with `Instruction` and
  `InstructionWithState<TState>`. Use `GetInstructionPath` for properties on
  the instruction object, `GetStatePath` for properties on request state, and
  `FormatInstruction` to wrap interpolated references in backticks.
- Build state paths from property selectors, including paths with non-negative
  constant array indexes such as `Items[0].Name` or `[0].Name`, without reading values.
- Create Noul, Box, Choice, and Score definitions with `QuestionDefinition`
  factories. The `*Interpolated` variants preserve references for automatic quoting.

### Changed

- JEV100 also suggests preserving interpolation as a `FormattableString`.
  The existing `Escape.Interpolated` code fix is unchanged.
- The analyzer NuGet package uses the shared JevRunner icon.
- **Breaking:** Removed the `ILoggerFactory` and `ILogger<JevRunner>` overloads
  of `JevRunner.Init` and `JevRunner.InitFromEnvironmentVariable`. Chain
  `.WithLoggerFactory(factory)` or `.WithLogger(logger)` after initialization.
  Omit that call to keep no-op logging.

## 0.8.0 (2026-11-17)

### Added

- Runner initialization with `ILoggerFactory` or `ILogger<JevRunner>` and
  environment-variable API keys (`JEV_TOKEN` by default, or a custom name).
  Null logging dependencies use no-op logging; missing variables and invalid
  keys are rejected.
- `IJevQueryProcessRequestBeforeExecution` support in the source generator.
  Implementing the interface enables generation without `[JevQuery]`; queries
  must still be partial and supply a readable `State`. Generated execution
  processes the request after adding questions and immediately before invoking
  the runner, using the returned request. Explicit implementations and inherited
  interfaces are supported. `GetRequest()` alone does not invoke the hook.
- Debug-level header diagnostics include client defaults, request-specific
  overrides, and content headers. Credential headers and configured API-key
  occurrences in other header values are redacted before logging, without
  modifying the transmitted headers. Headers added later by handlers or the
  transport are not included; request JSON logging remains unredacted.
- Regression tests cover initialization, missing and invalid keys, interface-only
  query discovery, preprocessing order and failures, request replacement,
  cancellation forwarding, and credential-safe header logging.
- Multipart image uploads using `FilePathAsset`, `ByteArrayAsset`, or a custom
  `IImageStreamAsset`. A JSON `request` part is followed by binary image parts;
  existing inline `ImageAsset` values can be included in the same request.
  The request content owns and disposes opened upload streams.
- Standalone image preparation with `AbsolutePath.CreateAssetWithAdjustments(...)`,
  returning an `AssetAndStateReference` without registering it. Register manually
  with `AddAssetStateAndReference(...)`, or expose it on a generated query.
  `Asset.ReadAsBytes()` reads inline or stream-backed image contents.
- Generated queries register non-null `AssetAndStateReference` properties in
  `AssetState` before constructing the request. Repeated identical registrations
  are reused; conflicting registrations throw `InvalidOperationException`.
  `JEV007` warns and skips automatic registration if the declared state type does
  not inherit from `AssetState` (including through a generic constraint).
- Preserved interpolations automatically backtick-quote the state reference in
  `AssetAndStateReference`. Added regression coverage for multipart upload,
  stream ownership, image preparation, byte reading, and generated registration.

### Changed

- **Breaking:** `Request.Execute(apiKey, ...)` now accepts `ILoggerFactory`
  instead of `ILogger<JevRunner>`. Use a factory, or initialize a runner with
  `JevRunner.Init(apiKey, logger)` and call `runner.Execute(request, cancellationToken)`.
- Playground demonstrates enabling long context through the query processing hook.
- Documented the generator's query-candidate and question-definition parameters.
- **Breaking:** `AddImageAsset` requires `base64Encode` and returns
  `ValueTask<TAssetState>`. Use `true` to keep inline Base64, or `false` for a
  file-backed multipart asset. In the latter branch, `assetName` is not used;
  use `new FilePathAsset(path).WithAssetName(...)` when a specific reference is needed.
- **Breaking:** `AddImageAssetWithAutoAdjustment` now returns the state
  synchronously; remove `await`. Unchanged images use file-backed assets and
  resized images use byte-backed PNG assets. Keep source files available until
  execution completes.
- **Breaking:** replace `Asset.Name` with `Asset.AssetName`. For stream assets,
  `AssetName` identifies the asset in state and the JSON assets map, while `Name`
  identifies its multipart field.
- Expanded XML summaries across public APIs. Repository builds now treat
  non-exhaustive switch expressions (`CS8509`) as errors.

### Fixed

- `JEV100` and `JEV101` now cover `AssetAndStateReference`, including derived
  records and generic constraints. Existing code fixes preserve interpolation
  arguments or remove redundant backticks, matching runtime formatting.
- Request bodies are serialized once and sent directly as UTF-8 JSON rather than
  being serialized again as a JSON string. JSON-only and multipart requests use
  the same payload, and debug logs preserve literal backtick references.

## 0.7.0

### Added

- Opt-in long context via `Request.LongContextEnabled` or chainable
  `EnableLongContext()`. Sends `TypeSafe-Danger-Zone-Long-Context: true` for that
  request only. Disabled by default; beyond the default 64 KB, TypeSafe cautions
  that requests are slower and less accurate. Enable only when needed.
- `Request.StrictValidation` defaults to `false`: unknown model identifiers and
  Box questions with `jev-1.13.0` log warnings but are still sent. Set it to `true`
  to throw `InvalidOperationException` before HTTP instead. The bundled
  known-version list may lag the API; these checks do not replace API validation.
- `JevVersions` identifier constants and known-version list, plus `JevModel`
  inspection helpers `IsLatest`, `IsPreview`, `IsKnownVersion`, and `IsVersion`.
- Request inspection helpers `HasBoxQuestion` and `HasImages`.
- `StateReference` and `StatePath` identify state fields and paths for backtick-quoted
  interpolation. `JevMessage` accepts `FormattableString` instructions, and
  `FormattableString.Escaped` quotes these arguments while preserving ordinary arguments.
- `AssetState.ToStateJson()` combines public readable properties on derived state
  classes with dictionary entries, honors JSON property naming and ignore attributes,
  and rejects duplicate JSON member names.
- Unit tests for feature helpers, model classification and selection, both validation
  modes, structured failure logging, and request-scoped danger-zone headers.

### Changed

- Automatic model selection always uses `JevModel.Latest`, including Box requests
  and questions added after construction. Explicit models remain unchanged.
  Box questions require `jev-1.14.0` or later.
- Version settings produce `0.7.0-dev-04` for Debug builds and `0.7.0` otherwise.
- README now documents long context and validation, corrects model selection,
  and uses the current image asset constructor.
- `AssetState.AddAsset`, `GetRequiredImageAsset`, and the image package's
  `AddImageAssetWithAutoAdjustment` now accept `StateReference` for state field names.
  Strings remain usable through implicit conversion, but empty names, whitespace,
  and backticks are rejected. `StatePath` applies the same text validation;
  neither type checks whether the referenced field exists.

### Fixed

- Request JSON now includes derived `AssetState` properties alongside asset
  references instead of silently omitting them. This also applies to asset state
  items in combined `JevMessage` content.

## 0.6.0

### Added

- `AssetState.GetRequiredAsset(name)` and `GetRequiredImageAsset(name)` retrieve
  registered assets by state field name. Missing assets and non-image assets in
  image lookups throw `InvalidOperationException`.
- Typed image validation errors: `NotASupportedImageError` for non-image,
  undecodable, or unsupported contents, and `ImageSizeExceededError` exposing the
  maximum encoded file size. Both support `GetErrorMessage()`.
- `FileData` supports image bytes and `Base64String` values, with `Bytes` and
  `Base64` accessors for either representation.
- `JevPrice` and `Usage.CalculateCost(price)` calculate costs from decimal rates per million input and output tokens. The output rate defaults to zero.
- `Usage.Zero`, `Usage.Add(other)`, and `IEnumerable<Usage>.SumUsage()` support immutable token-count aggregation. Empty sequences sum to zero.
- Unit coverage for pricing, addition, and aggregation, including zero and large counts and operand preservation.

### Changed

- **Breaking:** `ImageValidationResult` is now a union of `ValidImageResult` and
  `InvalidImageResult`. Pattern-match valid results for detected metadata and
  original encoded `Bytes`, or invalid results for `Errors` and `SuggestedScaling`.
  `IsValid` and `ThrowIfInvalid()` remain available on the union.
- `ImageValidator` returns typed errors instead of strings for files exceeding
  16 MiB and for non-image, undecodable, or unsupported contents.
- **Breaking:** `ImageAsset` accepts `FileData` instead of a base64 string. Pass
  bytes directly or use `new Base64String(value)` for encoded data. Replace
  `asset.Base64` with `asset.FileData.Base64`. `FromByteArray` is obsolete;
  use `new ImageAsset(name, format, bytes)` instead.
- **Breaking:** `Usage` is now a `readonly record struct` instead of a record class. Update code that depends on null, reference identity, or class constraints; use `Usage?` for an optional value.
- Generated query `Execute` methods accept `IJevRunner` rather than concrete
  `JevRunner`, supporting interface-typed runners and alternative implementations.
  Cancellation-token forwarding and typed response wrappers are unchanged.
- Version settings now produce `0.6.0-dev-04` for Debug builds and
  `0.6.0` for non-Debug builds.

### Fixed

- Undersized image width and height validation messages now report that the
  dimension is too small rather than too high.
- Migrated image asset and request tests to `FileData`, fixing test project
  compilation after the API change.
- Updated the source-generator tests' independent runtime contract for `IJevRunner`
  and added interface-typed execution and generated-signature coverage, retaining
  request, cancellation-token, and response-wrapper checks.
- Corrected a typo in the typed response lookup test documentation.

## 0.5.0

### Added

- `ImageAsset.FromByteArray(name, format, bytes)` encodes bytes as standard padded
  base64 without line breaks or a `data:` prefix; callers supply the matching format.
- `ImageValidationResult` exposes typed dimension or string errors, `SuggestedScaling`,
  and `ThrowIfInvalid()`. Errors expose `GetErrorMessage()`; `ImageDimensionError.GetErrors()`
  checks both dimensions against inclusive custom bounds.
- Result-level scaling suggestions group dimension violations: undersized dimensions
  suggest upscaling, oversized dimensions suggest downscaling, and mixed violations
  report `ScalingNotPossible`. With no dimension errors the suggestion is `None`,
  even if other validation errors exist. Suggestions do not guarantee valid output.
- Experimental `AssetState.AddImageAssetWithAutoAdjustment` validates, attempts one
  suggested resize, and registers the result. Unchanged files retain their format
  and bytes; resized images become PNG. File access consistently uses the supplied
  file system. Scaled output is not revalidated; see the image README for limitations.
- Image package `ImageScaler.Upscale` and `Downscale` use the shorter/longer side
  to proportionally reach the minimum/maximum bound (280/1568 by default), returning
  PNG bytes without changing the source. Results still outside the other API
  dimension limit are returned without validation errors.
- Optional image package `ImageValidator` for per-file PNG/JPEG validation,
  dimensions, file size, animation, EXIF orientation, and decoding checks, returning
  detected properties and errors without modifying the file. Request-wide limits
  still require separate validation.
- Experimental image requests using base64-encoded assets and automatic
  `TypeSafe-Danger-Zone-Images` opt-in. `AssetState.AddImageAsset` loads images
  asynchronously through TruePath with optional injectable file access.
- Runtime and source-generated Box questions, normalized `BoxAnswer` coordinates
  with confidence, and typed answer accessors and response wrapper properties.
- Optional `JRK.JevRunner.Image` package with a SkiaSharp `BoxRenderer` that draws
  one or multiple boxes and returns PNG bytes without modifying the source image.
- `AnswerExtensions` filtering helpers: `OnlyNoul()`, `OnlyChoice()`,
  `OnlyScoreAnswer()`, and `OnlyBoxAnswer()` return answers of the selected type.
- API error response content through `JevKnownException.Content`, plus known-error
  handling for HTTP 400, 413, 415, and 529 alongside existing 509 support.
- FileGrouping command-line sample for classifying files with generated Jev
  choice queries, moving them into category folders, and reporting token usage
  and request counts. Files classified as `Indeterminate` are left in place.
- FileGrouping run instructions and file-move safety guidance in the samples
  README, with a link from the main README.

### Changed

- Playground demonstrates automatic image adjustment and head/mustache detection,
  prints all named answers, and renders box answers with confidence of at least
  0.65, relying on automatic model selection instead of an explicit preview model.
- Image rendering accepts multiple boxes through the preview C# `AppliedBox` union.
- Error translation reads response bodies asynchronously. Documentation and
  regression coverage have been expanded for image requests and API errors.

### Fixed

- Requests without an explicit model re-evaluate model selection before execution:
  Box questions added after construction select `JevModel.Preview`; requests without
  Box questions use `JevModel.Latest`. Explicit model choices are preserved.
- HTTP exception messages preserve the failure description and returned error
  content. Plain-text and malformed JSON bodies remain available as raw content
  instead of masking the HTTP failure with a JSON parsing exception.
- Duplicate asset state fields no longer replace previously registered assets
  before throwing.

## 0.3.1

### Changed

- Removed unnecessary Jetbrains.Annotation dependency

## 0.3.0

### Added

- Generated `Execute` methods for annotated queries, forwarding the generated
  request and optional cancellation token to `JevRunner` and returning
  `Task<{QueryName}ResponseWrapper>` with typed question properties and the original
  `.Response`.
- Generated `{QueryName}ResponseWrapper` classes that expose the original
  `Response` and getter-only, typed answer properties for each supported question.
  These properties reuse the query's required-answer lookup logic, including
  errors for missing answers or mismatched answer types. Wrappers support nested
  and generic queries and escaped question names.
- Source-generator test coverage for query execution, cancellation-token
  forwarding, response wrappers, all supported answer types, live answer lookups,
  lookup failures, and nested generic queries.

### Changed

- Generated `query.Execute(runner, cancellationToken)` now returns a response
  wrapper instead of a raw `Response`. After awaiting it, use the wrapper's named
  question properties for typed answers, or `.Response` where a raw `Response`
  is required, including calls to existing `Get{QuestionName}Answer(Response)`
  accessors. `GetRequest()` remains available for manual execution.

### Fixed

- Generated wrapper-returning `Execute` methods preserve generic query type
  arguments and avoid naming their response local after a containing type parameter.

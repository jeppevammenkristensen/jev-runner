using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using JRK.JevRunner.Infrastructure;
using JRK.JevRunner.Requests;
using JRK.JevRunner.Responses;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using TruePath;
using Xunit;

// ReSharper disable AccessToDisposedClosure

namespace JRK.JevRunner.Tests;

/// <summary>
/// Verifies request submission, representative returned answers, and HTTP failure handling without network access.
/// </summary>
[TestSubject(typeof(JevRunner))]
public class JevRunnerTest
{
    /// <summary>
    /// Outgoing JSON and request logs preserve backticks while quotes, backslashes, and controls still round-trip.
    /// </summary>
    /// <param name="multipart">Whether the JSON is sent as a multipart request part.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Execute_JsonPreservesLiteralBackticks(bool multipart)
    {
        const string instructions = "Inspect `photo` and \"quoted text\" at C:\\images.\nLiteral escape: \\u0060";
        const string stateText = "State with `reference`, \"quotes\", \\ and \t.";
        string? sentJson = null;
        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            var content = multipart
                ? Assert.IsType<MultipartFormDataContent>(message.Content).First()
                : message.Content!;
            Assert.Equal("application/json", content.Headers.ContentType!.MediaType);
            sentJson = await content.ReadAsStringAsync(cancellationToken);
            Assert.Contains("`photo`", sentJson);
            Assert.Contains("`reference`", sentJson);
            Assert.DoesNotContain(@"\u0060photo\u0060", sentJson);
            var parsed = JsonNode.Parse(sentJson)!;
            Assert.Equal(stateText, parsed["state"]!["text"]!.GetValue<string>());
            Assert.Equal(instructions, parsed["questions"]!["visible"]!["instructions"]!.GetValue<string>());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"answers":{},"usage":{"input_tokens":1,"output_tokens":0}}""",
                    Encoding.UTF8, "application/json")
            };
        }));
        var logger = new RequestJsonLogger();
        var request = new Request(new {text = stateText}, JevModel.Latest)
            .AddQuestion(new NoulQuestion("visible", instructions, null));
        if (multipart)
            request.Assets.Add((IImageStreamAsset)new TestImageStreamAsset(
                "image", "png", "image-part", () => new MemoryStream([1, 2, 3])));

        await new JevRunner(new JevOptions("test-api-key"), client, logger)
            .Execute(request, TestContext.Current.CancellationToken);

        Assert.NotNull(sentJson);
        Assert.Equal("Request json " + sentJson, logger.RequestMessage);
    }

    /// <summary>Stream assets upload raw bytes while existing assets retain their Base64 representation.</summary>
    [Fact]
    public async Task Execute_StreamImage_UsesMultipartAndDisposesStream()
    {
        var stream = new MemoryStream(new byte[] {1, 2, 3});
        var opened = false;
        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            Assert.True(opened);
            Assert.Equal("true", Assert.Single(message.Headers.GetValues("TypeSafe-Danger-Zone-Images")));
            var multipart = Assert.IsType<MultipartFormDataContent>(message.Content);
            var parts = multipart.ToArray();
            Assert.Equal(2, parts.Length);
            Assert.Equal("request", parts[0].Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.Equal("application/json", parts[0].Headers.ContentType!.MediaType);
            var json = JsonNode.Parse(await parts[0].ReadAsStringAsync(cancellationToken))!;
            Assert.Equal("custom-stream-part", json["assets"]!["stream-ref"]!["part"]!.GetValue<string>());
            Assert.Null(json["assets"]!["stream-ref"]!["data_base64"]);
            Assert.Equal("AQID", json["assets"]!["inline-ref"]!["data_base64"]!.GetValue<string>());
            Assert.Equal("custom-stream-part", parts[1].Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.Equal(new byte[] {1, 2, 3}, await parts[1].ReadAsByteArrayAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"answers":{},"usage":{"input_tokens":1,"output_tokens":0}}""",
                    Encoding.UTF8, "application/json")
            };
        }));
        var request = new Request(new {photo = "stream-ref", other = "inline-ref"}, JevModel.Latest)
            .AddQuestion(new NoulQuestion("visible", "Is a person visible in `photo`?", null));
        request.Assets.Add((IImageStreamAsset) new TestImageStreamAsset("stream-ref", "jpg", "custom-stream-part", () =>
        {
            opened = true;
            return stream;
        }));
        request.Assets.Add(new ImageAsset("inline-ref", "jpg", new Base64String("AQID")));
        Assert.False(opened);

        await CreateRunner(client).Execute(request, TestContext.Current.CancellationToken);

        Assert.False(stream.CanRead);
    }

    /// <summary>
    /// File-backed assets preserve their state reference when the multipart field name changes.
    /// </summary>
    /// <param name="partName">An optional multipart field name overriding the generated default.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("custom-part")]
    public async Task Execute_FilePathImage_UsesFileMetadataAndPartName(string? partName)
    {
        var fileSystem = new MockFileSystem();
        var path = new AbsolutePath(@"C:\images\photo.jpg");
        fileSystem.AddFile(path.Value, new MockFileData(new byte[] {1, 2, 3}));
        var asset = new FilePathAsset(path, fileSystem);
        var assetName = asset.AssetName;
        if (partName is not null)
            asset.WithName(partName);
        var expectedPartName = partName ?? assetName;

        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            var parts = Assert.IsType<MultipartFormDataContent>(message.Content).ToArray();
            Assert.Equal(2, parts.Length);
            var json = JsonNode.Parse(await parts[0].ReadAsStringAsync(cancellationToken))!;
            Assert.Equal(assetName, json["state"]!["photo"]!.GetValue<string>());
            Assert.Equal("image", json["assets"]![assetName]!["type"]!.GetValue<string>());
            Assert.Equal("jpg", json["assets"]![assetName]!["format"]!.GetValue<string>());
            Assert.Equal(expectedPartName, json["assets"]![assetName]!["part"]!.GetValue<string>());
            Assert.Null(json["assets"]![assetName]!["data_base64"]);
            Assert.Equal(expectedPartName, parts[1].Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.Equal("photo.jpg", parts[1].Headers.ContentDisposition!.FileName!.Trim('"'));
            Assert.Equal(new byte[] {1, 2, 3}, await parts[1].ReadAsByteArrayAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"answers":{},"usage":{"input_tokens":1,"output_tokens":0}}""",
                    Encoding.UTF8, "application/json")
            };
        }));
        var request = new Request(new {photo = assetName}, JevModel.Latest);
        request.Assets.Add((IImageStreamAsset) asset);

        await CreateRunner(client).Execute(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Already-opened image streams are disposed if another asset fails to open before sending.</summary>
    [Fact]
    public async Task Execute_StreamOpeningFails_DisposesPreviouslyOpenedStreamsWithoutSending()
    {
        using var stream = new MemoryStream(new byte[] {1, 2, 3});
        var failure = new IOException("Cannot open image");
        var sent = false;
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) =>
        {
            sent = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }));
        var request = new Request("state", JevModel.Latest);
        request.Assets.Add((IImageStreamAsset) new TestImageStreamAsset("first", "jpg", "first-part", () => stream));
        request.Assets.Add(
            (IImageStreamAsset) new TestImageStreamAsset("second", "jpg", "second-part", () => throw failure));

        var actual = await Assert.ThrowsAsync<IOException>(() =>
            CreateRunner(client).Execute(request, TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        Assert.False(sent);
        Assert.False(stream.CanRead);
    }

    /// <summary>Box questions trigger experimental opt-in and their documented answers survive the HTTP pipeline.</summary>
    /// <remarks>The asset-free case verifies header selection only; the live API still requires an image.</remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Execute_BoxQuestion_SendsOptInAndParsesBoxAnswer(bool includeAsset)
    {
        using var httpResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                                        {
                                          "model": "jev-1.14.0",
                                          "answers": {
                                            "mug": {
                                              "type": "box",
                                              "box": {"top": 0.25, "bottom": 0.82, "left": 0.44, "right": 0.84},
                                              "confidence": 0.92
                                            },
                                            "mug_visible": {"type": "noul", "noul": 0.95}
                                          },
                                          "usage": {"input_tokens": 290, "output_tokens": 21}
                                        }
                                        """, Encoding.UTF8, "application/json")
        };
        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            Assert.Equal("true", Assert.Single(message.Headers.GetValues("TypeSafe-Danger-Zone-Images")));
            Assert.Equal("application/json", message.Content!.Headers.ContentType!.MediaType);
            var body = JsonNode.Parse(await message.Content.ReadAsStringAsync(cancellationToken))!;
            Assert.Equal("jev-1.14.0", body["model"]!.GetValue<string>());
            Assert.Equal("box", body["questions"]!["mug"]!["type"]!.GetValue<string>());
            if (includeAsset)
                Assert.Single(body["assets"]!.AsObject());
            else
                Assert.False(body.AsObject().ContainsKey("assets"));
            return httpResponse;
        }));
        var request = new Request(new {photo = "image-ref"}, new JevModel("jev-1.14.0"))
            .AddQuestion(new BoxQuestion("mug", "the coffee mug in `photo`"))
            .AddQuestion(new NoulQuestion("mug_visible", "Is there a mug in `photo`?", null));
        if (includeAsset)
            request.Assets.Add(new ImageAsset("image-ref", "jpg", new Base64String("AQID")));

        var response = await CreateRunner(client).Execute(request, TestContext.Current.CancellationToken);

        Assert.Equal(2, response.Answers.Count);
        var box = Assert.IsType<BoxAnswer>(response.Answers[0].Answer.Value);
        Assert.Equal("mug", response.Answers[0].Name);
        Assert.Equal(0.25, box.Top);
        Assert.Equal(0.82, box.Bottom);
        Assert.Equal(0.44, box.Left);
        Assert.Equal(0.84, box.Right);
        Assert.Equal(0.92, box.Confidence.Value);
        Assert.Equal(0.95, response.GetRequiredNoulAnswer("mug_visible").Noul.Value);
        Assert.Equal(new Usage(290, 21), response.Usage);
    }

    /// <summary>The experimental header is request-scoped and only image requests upload asset data.</summary>
    [Fact]
    public async Task Execute_ImageThenTextRequest_SendsImageHeaderOnlyForImageRequest()
    {
        var calls = 0;
        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            var body = JsonNode.Parse(await message.Content!.ReadAsStringAsync(cancellationToken))!;
            if (calls++ == 0)
            {
                Assert.Equal("true", Assert.Single(message.Headers.GetValues("TypeSafe-Danger-Zone-Images")));
                Assert.Equal("image-ref", body["state"]!["photo"]!.GetValue<string>());
                Assert.Equal("AQID", body["assets"]!["image-ref"]!["data_base64"]!.GetValue<string>());
            }
            else
            {
                Assert.False(message.Headers.Contains("TypeSafe-Danger-Zone-Images"));
                Assert.False(body.AsObject().ContainsKey("assets"));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"answers":{},"usage":{"input_tokens":1,"output_tokens":0}}""",
                    Encoding.UTF8, "application/json")
            };
        }));
        var runner = CreateRunner(client);
        var state = new AssetState().AddAsset("photo", new ImageAsset("image-ref", "jpg", new Base64String("AQID")));

        await runner.Execute(new Request(state, null), TestContext.Current.CancellationToken);
        await runner.Execute(CreateRequest(), TestContext.Current.CancellationToken);

        Assert.Equal(2, calls);
    }

    /// <summary>The HTTP pipeline preserves both structured and plain-text error bodies.</summary>
    [Theory]
    [InlineData("""{"error":"Invalid image"}""", true)]
    [InlineData("Invalid image", false)]
    public async Task Execute_ErrorBody_ThrowsKnownExceptionWithContent(string body, bool isJson)
    {
        using var httpResponse = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body)
        };
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) => Task.FromResult(httpResponse)));

        var error = await Assert.ThrowsAsync<JevKnownException>(() =>
            CreateRunner(client).Execute(CreateRequest(), TestContext.Current.CancellationToken));

        Assert.NotNull(error.Content);
        if (isJson)
        {
            var node = Assert.IsAssignableFrom<JsonNode>(error.Content.Value.Value);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(body), node));
        }
        else
        {
            Assert.Equal(body, Assert.IsType<string>(error.Content.Value.Value));
        }

        Assert.Equal(HttpStatusCode.BadRequest, Assert.IsType<HttpRequestException>(error.InnerException).StatusCode);
    }

    /// <summary>
    /// Switching to the US-only endpoint and back changes the destination of subsequent requests.
    /// </summary>
    [Fact]
    public async Task Execute_WithEndpoint_SwitchesBetweenUsOnlyAndDefault()
    {
        var destinations = new List<Uri>();
        using var client = CreateRecordingClient(destinations);
        var runner = CreateRunner(client);

        Assert.Same(runner, runner.WithEndpoint(JevEndpoints.UsOnlyEndpoint));
        Assert.Equal(JevEndpoints.UsOnlyEndpoint, runner.Endpoint);
        await runner.Execute(CreateRequest(), TestContext.Current.CancellationToken);

        runner.WithEndpoint(JevEndpoints.DefaultEndpoint);
        await runner.Execute(CreateRequest(), TestContext.Current.CancellationToken);

        Assert.Collection(destinations,
            uri => Assert.Equal(new Uri("https://api.us.typesafe.ai/v1/systemone"), uri),
            uri => Assert.Equal(new Uri("https://api.typesafe.ai/v1/systemone"), uri));
    }

    /// <summary>
    /// A custom endpoint is a complete request URI, not a domain to which the runner appends a path.
    /// </summary>
    [Fact]
    public async Task Execute_WithCustomEndpoint_PreservesPathAndQuery()
    {
        var destinations = new List<Uri>();
        using var client = CreateRecordingClient(destinations);
        var uri = new Uri("https://proxy.example.test:8443/custom/systemone?version=2");
        var runner = CreateRunner(client).WithEndpoint((SystemOneEndpoint)uri);

        await runner.Execute(CreateRequest(), TestContext.Current.CancellationToken);

        Assert.Equal(uri, Assert.Single(destinations));
    }

    /// <summary>
    /// The default endpoint receives an authenticated JSON request and its successful response supplies named answers and usage.
    /// </summary>
    [Fact]
    public async Task Execute_Success_SubmitsRequestAndReturnsNamedAnswersAndUsage()
    {
        using var httpResponse = new HttpResponseMessage(HttpStatusCode.OK);
        httpResponse.Content = new StringContent("""
                                                 {
                                                   "answers": {
                                                     "approved": { "type": "noul", "noul": 0.75 },
                                                     "priority": {
                                                       "type": "choice",
                                                       "choice": "urgent",
                                                       "probabilities": { "urgent": 0.8, "normal": 0.2 },
                                                       "confidence": 0.9
                                                     }
                                                   },
                                                   "usage": { "input_tokens": 120, "output_tokens": 30 }
                                                 }
                                                 """, Encoding.UTF8, "application/json");
        var callCount = 0;
        using var client = new HttpClient(new FakeHttpMessageHandler(async (message, cancellationToken) =>
        {
            callCount++;
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal(new Uri("https://api.typesafe.ai/v1/systemone"), message.RequestUri);
            Assert.Equal("Bearer", message.Headers.Authorization!.Scheme);
            Assert.Equal("test-api-key", message.Headers.Authorization.Parameter);
            Assert.NotNull(message.Content);
            Assert.Equal("application/json", message.Content.Headers.ContentType!.MediaType);
            var body = JsonNode.Parse(await message.Content.ReadAsStringAsync(cancellationToken))!;
            Assert.Equal("request state", body["state"]!.GetValue<string>());
            Assert.Equal("jev-latest", body["model"]!.GetValue<string>());
            Assert.Equal("noul", body["questions"]!["approved"]!["type"]!.GetValue<string>());
            Assert.Equal("choice", body["questions"]!["priority"]!["type"]!.GetValue<string>());
            Assert.False(body.AsObject().ContainsKey("assets"));
            return httpResponse;
        }));
        var runner = CreateRunner(client);
        Assert.Equal(JevEndpoints.DefaultEndpoint, runner.Endpoint);
        var request = new Request("request state", JevModel.Latest)
        {
            Questions =
            [
                new NoulQuestion("approved", "Is this approved?", null),
                new ChoiceQuestion("priority", "Choose a priority",
                    OneOrMore<ChoiceCriteria>.FromEnumerable(
                        [new ChoiceCriteria("urgent", "Urgent"), new ChoiceCriteria("normal", "Normal")]))
            ]
        };

        var response = await runner.Execute(request, TestContext.Current.CancellationToken);

        Assert.Equal(1, callCount);
        Assert.Equal(2, response.Answers.Count);
        Assert.Equal(0.75, response.GetRequiredNoulAnswer("approved").Noul.Value);
        var priority = response.GetRequiredChoiceAnswer("priority");
        Assert.Equal("urgent", priority.Choice);
        Assert.Equal(0.9, priority.Confidence.Value);
        Assert.Equal(2, priority.Probabilities.Length);
        Assert.Equal(new Usage(120, 30), response.Usage);
    }

    /// <summary>
    /// Usage is parsed from snake-case fields as 64-bit counts, even when no answers are returned.
    /// </summary>
    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(120L, 30L)]
    [InlineData(2147483648L, 4294967296L)]
    public async Task Execute_EmptyAnswers_DeserializesUsage(long inputTokens, long outputTokens)
    {
        using var httpResponse = new HttpResponseMessage(HttpStatusCode.OK);
        httpResponse.Content = new StringContent($$"""
                                                   {
                                                     "answers": {},
                                                     "usage": {
                                                       "input_tokens": {{inputTokens}},
                                                       "output_tokens": {{outputTokens}}
                                                     }
                                                   }
                                                   """, Encoding.UTF8, "application/json");
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) => Task.FromResult(httpResponse)));
        var runner = CreateRunner(client);

        var response = await runner.Execute(CreateRequest(), TestContext.Current.CancellationToken);

        Assert.Empty(response.Answers);
        Assert.Equal(inputTokens, response.Usage.InputTokens);
        Assert.Equal(outputTokens, response.Usage.OutputTokens);
    }

    /// <summary>
    /// Known HTTP error responses receive actionable messages and retain the HTTP failure as their cause.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Bad request")]
    [InlineData(HttpStatusCode.Unauthorized,
        "The request was forbidden. Ensure that you called with a valid api token")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge,
        "The request exceeds an API size limit. Reduce the request body or image sizes.")]
    [InlineData(HttpStatusCode.UnsupportedMediaType,
        "The request uses an unsupported Content-Encoding or more than one compression layer.")]
    [InlineData(HttpStatusCode.UnprocessableEntity,
        "The request body failed validation — for example a missing required field or a malformed question. The body details the offending field.")]
    [InlineData(HttpStatusCode.TooManyRequests, "You may have exceeded your rate limit")]
    [InlineData((HttpStatusCode) 509, "TypeSafe is temporarily overloaded. Retry after a short delay.")]
    [InlineData((HttpStatusCode) 529, "TypeSafe is temporarily overloaded. Retry after a short delay.")]
    public async Task Execute_KnownErrorStatus_ThrowsKnownException(HttpStatusCode statusCode, string expectedMessage)
    {
        using var httpResponse = new HttpResponseMessage(statusCode);
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) => Task.FromResult(httpResponse)));
        var runner = CreateRunner(client);

        var exception = await Assert.ThrowsAsync<JevKnownException>(() =>
            runner.Execute(CreateRequest(), TestContext.Current.CancellationToken));

        Assert.Equal(expectedMessage, exception.Message);
        var httpException = Assert.IsType<HttpRequestException>(exception.InnerException);
        Assert.Equal(statusCode, httpException.StatusCode);
    }

    /// <summary>
    /// Unmapped HTTP error responses remain HTTP exceptions with their original status code.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData((HttpStatusCode) 599)]
    public async Task Execute_UnknownErrorStatus_ThrowsHttpRequestException(HttpStatusCode statusCode)
    {
        using var httpResponse = new HttpResponseMessage(statusCode);
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) => Task.FromResult(httpResponse)));
        var runner = CreateRunner(client);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            runner.Execute(CreateRequest(), TestContext.Current.CancellationToken));

        Assert.Equal(statusCode, exception.StatusCode);
    }

    /// <summary>
    /// A transport failure before receiving a response passes through as the original exception.
    /// </summary>
    [Fact]
    public async Task Execute_TransportFailure_PreservesOriginalException()
    {
        var original = new HttpRequestException("Connection failed");
        using var client = new HttpClient(new FakeHttpMessageHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(original)));
        var runner = CreateRunner(client);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            runner.Execute(CreateRequest(), TestContext.Current.CancellationToken));

        Assert.Same(original, exception);
        Assert.Null(exception.StatusCode);
    }

    /// <summary>
    /// Captures the formatted request JSON log to verify it matches the outgoing payload.
    /// </summary>
    private sealed class RequestJsonLogger : ILogger<JevRunner>
    {
        public string? RequestMessage { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (message.StartsWith("Request json ", StringComparison.Ordinal))
                RequestMessage = message;
        }
    }

    /// <summary>
    /// Records request destinations and returns a successful response without network access.
    /// </summary>
    /// <param name="destinations">Receives the request URIs in submission order.</param>
    private static HttpClient CreateRecordingClient(List<Uri> destinations) =>
        new(new FakeHttpMessageHandler((message, _) =>
        {
            destinations.Add(Assert.IsType<Uri>(message.RequestUri));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"answers":{},"usage":{"input_tokens":1,"output_tokens":0}}""",
                    Encoding.UTF8, "application/json")
            });
        }));

    private static JevRunner CreateRunner(HttpClient client) =>
        new(new JevOptions("test-api-key"), client, NullLogger<JevRunner>.Instance);

    private static Request CreateRequest() => new("request state", JevModel.Latest);

    /// <summary>
    /// Supplies distinct state and multipart references and a tracked stream factory without file-system access.
    /// </summary>
    /// <param name="assetName">The asset reference stored in request state.</param>
    /// <param name="format">The encoded image format.</param>
    /// <param name="name">The multipart field name.</param>
    /// <param name="openRead">The factory used to open the tracked stream.</param>
    private sealed class TestImageStreamAsset(
        string assetName,
        string format,
        string name,
        Func<Stream> openRead) : IImageStreamAsset
    {
        /// <summary>
        /// Gets the multipart field name.
        /// </summary>
        public string Name { get; } = name;

        /// <summary>
        /// Gets the asset name referenced by request state.
        /// </summary>
        public string AssetName { get; } = assetName;

        /// <summary>
        /// Gets the file name reported in the multipart upload.
        /// </summary>
        public string FileName => "photo.jpg";

        /// <summary>Gets the image format used in request metadata.</summary>
        public string Format { get; } = format;

        /// <summary>Invokes the factory so the test can track opening and disposal.</summary>
        public Stream OpenRead() => openRead();
    }

    /// <summary>
    /// Supplies a per-test HTTP response or failure through the injected client's normal send pipeline.
    /// </summary>
    private sealed class FakeHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync) : HttpMessageHandler
    {
        /// <summary>
        /// Delegates the outgoing request to the test's response callback.
        /// </summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => sendAsync(request, cancellationToken);
    }
}

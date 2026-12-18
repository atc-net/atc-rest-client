namespace Atc.Rest.Client.Builder;

internal class MessageResponseBuilder : IMessageResponseBuilder
{
    private static readonly EndpointResponse EmptyResponse
        = new(
            isSuccess: false,
            HttpStatusCode.InternalServerError,
            string.Empty,
            contentObject: null,
            new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// The one serializer of a text registration, so a text registration is known by it
    /// </summary>
    private static readonly ContentSerializerDelegate TextContent = content => content;

    /// <summary>
    /// The one serializer of a registration without content (a file), so such a registration is known by it
    /// </summary>
    private static readonly ContentSerializerDelegate EmptyContent = _ => null;

    private readonly HttpResponseMessage? response;
    private readonly IContractSerializer serializer;
    private readonly Dictionary<HttpStatusCode, (ContentSerializerDelegate Serializer, Type TargetType)> responseSerializers;
    private readonly Dictionary<HttpStatusCode, bool> responseCodes;
    private readonly Dictionary<HttpStatusCode, Dictionary<string, (ContentSerializerDelegate Serializer, Type TargetType)>> mediaTypeSerializers;
    private readonly int maxStreamRecordLength;
    private readonly int maxErrorContentLength;
    private (ContentSerializerDelegate Serializer, Type TargetType)? defaultErrorSerializer;

    public MessageResponseBuilder(
        HttpResponseMessage? response,
        IContractSerializer serializer,
        int maxStreamRecordLength = AtcRestClientOptions.DefaultMaxStreamRecordLength,
        int maxErrorContentLength = AtcRestClientOptions.DefaultMaxErrorContentLength)
    {
        this.response = response;
        this.serializer = serializer;
        this.maxStreamRecordLength = maxStreamRecordLength;
        this.maxErrorContentLength = maxErrorContentLength;
        responseSerializers = [];
        responseCodes = [];
        mediaTypeSerializers = [];
    }

    private delegate object? ContentSerializerDelegate(string content);

    private static (ContentSerializerDelegate Serializer, Type TargetType) EmptySerializer
        => (EmptyContent, typeof(object));

    /// <summary>
    /// A declared text body is the text as it came - also when it is empty or only whitespace
    /// </summary>
    private static (ContentSerializerDelegate Serializer, Type TargetType) TextSerializer
        => (TextContent, typeof(string));

    public IMessageResponseBuilder AddErrorResponse(HttpStatusCode statusCode)
        => AddEmptyResponse(statusCode, isSuccess: false);

    public IMessageResponseBuilder AddErrorResponse<TResponseContent>(
        HttpStatusCode statusCode)
        => AddTypedResponse<TResponseContent>(statusCode, isSuccess: false);

    public IMessageResponseBuilder AddErrorResponse<TResponseContent>(
        HttpStatusCode statusCode,
        string mediaType)
        => AddTypedResponse<TResponseContent>(statusCode, mediaType, isSuccess: false);

    public IMessageResponseBuilder AddSuccessResponse(HttpStatusCode statusCode)
        => AddEmptyResponse(statusCode, isSuccess: true);

    public IMessageResponseBuilder AddSuccessResponse(
        HttpStatusCode statusCode,
        string mediaType)
        => AddMediaTypeResponse(statusCode, mediaType, EmptySerializer, isSuccess: true);

    public IMessageResponseBuilder AddSuccessResponse<TResponseContent>(
        HttpStatusCode statusCode)
        => AddTypedResponse<TResponseContent>(statusCode, isSuccess: true);

    public IMessageResponseBuilder AddSuccessResponse<TResponseContent>(
        HttpStatusCode statusCode,
        string mediaType)
        => AddTypedResponse<TResponseContent>(statusCode, mediaType, isSuccess: true);

    public IMessageResponseBuilder AddSuccessTextResponse(
        HttpStatusCode statusCode)
        => AddTextResponse(statusCode, isSuccess: true);

    public IMessageResponseBuilder AddSuccessTextResponse(
        HttpStatusCode statusCode,
        string mediaType)
        => AddMediaTypeResponse(statusCode, mediaType, TextSerializer, isSuccess: true);

    public IMessageResponseBuilder AddErrorTextResponse(
        HttpStatusCode statusCode)
        => AddTextResponse(statusCode, isSuccess: false);

    public IMessageResponseBuilder AddDefaultErrorResponse<TResponseContent>()
    {
        defaultErrorSerializer = CreateTypedSerializer<TResponseContent>();
        return this;
    }

    public IMessageResponseBuilder AddDefaultErrorResponse()
    {
        defaultErrorSerializer = EmptySerializer;
        return this;
    }

    public IMessageResponseBuilder AddDefaultErrorTextResponse()
    {
        defaultErrorSerializer = TextSerializer;
        return this;
    }

    public async Task<TResult> BuildResponseAsync<TResult>(
        Func<EndpointResponse, TResult> factory,
        CancellationToken cancellationToken)
    {
        if (response is null)
        {
            return factory(EmptyResponse);
        }

        if (IsUnanswered(response))
        {
            return factory(await BuildUnansweredResponseAsync(response, cancellationToken).ConfigureAwait(false));
        }

        if (IsReadAsText(response))
        {
            var (content, isTruncated) = await ReadTextAsync(response, cancellationToken).ConfigureAwait(false);

            // An error body that was cut at the limit is no document to deserialize
            object? contentResponse = content;
            var serializerInfo = isTruncated ? null : GetSerializer(response);
            if (serializerInfo is not null)
            {
                try
                {
                    contentResponse = serializerInfo.Value.Serializer.Invoke(content);
                }
                catch (Exception ex)
                {
                    if (IsSuccessStatus(response))
                    {
                        throw new RestClientDeserializationException(
                            $"Failed to deserialize response content to {serializerInfo.Value.TargetType.Name} for status code {(int)response.StatusCode} ({response.StatusCode})",
                            ex,
                            response.StatusCode,
                            content,
                            serializerInfo.Value.TargetType);
                    }
                }
            }

            return factory(new EndpointResponse(
                IsSuccessStatus(response),
                response.StatusCode,
                content,
                contentResponse,
                GetHeaders(response)));
        }

        var contentObject = await response
            .Content
            .ReadAsByteArrayAsync(cancellationToken)
            .ConfigureAwait(false);

        return factory(new EndpointResponse(
                IsSuccessStatus(response),
                response.StatusCode,
                string.Empty,
                contentObject,
                GetHeaders(response)));
    }

    public Task<EndpointResponse<TSuccessContent>> BuildResponseAsync<TSuccessContent>(
        CancellationToken cancellationToken) =>
        BuildResponseAsync(
            r => new EndpointResponse<TSuccessContent>(r),
            cancellationToken);

    public Task<EndpointResponse<TSuccessContent, TErrorContent>>
        BuildResponseAsync<TSuccessContent, TErrorContent>(
            CancellationToken cancellationToken) =>
        BuildResponseAsync(
            r => new EndpointResponse<TSuccessContent, TErrorContent>(r),
            cancellationToken);

    public async Task<BinaryEndpointResponse> BuildBinaryResponseAsync(
        CancellationToken cancellationToken)
    {
        if (response is null)
        {
            return new BinaryEndpointResponse(
                isSuccess: false,
                HttpStatusCode.InternalServerError,
                content: null,
                contentType: null,
                fileName: null,
                contentLength: null,
                errorContent: null);
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        var contentLength = response.Content.Headers.ContentLength;

        if (!IsAnswer(response))
        {
            var (errorContent, errorContentObject) = await ReadErrorContentAsync(response, cancellationToken).ConfigureAwait(false);

            return new BinaryEndpointResponse(
                isSuccess: false,
                response.StatusCode,
                content: null,
                contentType,
                fileName: null,
                contentLength,
                errorContent,
                errorContentObject,
                GetHeaders(response));
        }

        var content = await response
            .Content
            .ReadAsByteArrayAsync(cancellationToken)
            .ConfigureAwait(false);

        return new BinaryEndpointResponse(
            isSuccess: true,
            response.StatusCode,
            content,
            contentType,
            GetFileName(response.Content.Headers.ContentDisposition),
            contentLength,
            errorContent: null,
            errorContentObject: null,
            GetHeaders(response));
    }

    public async Task<StreamBinaryEndpointResponse> BuildStreamBinaryResponseAsync(
        CancellationToken cancellationToken)
    {
        if (response is null)
        {
            return new StreamBinaryEndpointResponse(
                isSuccess: false,
                HttpStatusCode.InternalServerError,
                contentStream: null,
                contentType: null,
                fileName: null,
                contentLength: null,
                errorContent: null);
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        var contentLength = response.Content.Headers.ContentLength;

        if (!IsAnswer(response))
        {
            var (errorContent, errorContentObject) = await ReadErrorContentAsync(response, cancellationToken).ConfigureAwait(false);

            return new StreamBinaryEndpointResponse(
                isSuccess: false,
                response.StatusCode,
                contentStream: null,
                contentType,
                fileName: null,
                contentLength,
                errorContent,
                errorContentObject,
                GetHeaders(response));
        }

        var contentStream = await response
            .Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        return new StreamBinaryEndpointResponse(
            isSuccess: true,
            response.StatusCode,
            contentStream,
            contentType,
            GetFileName(response.Content.Headers.ContentDisposition),
            contentLength,
            errorContent: null,
            errorContentObject: null,
            GetHeaders(response));
    }

    public async IAsyncEnumerable<T?> BuildStreamingResponseAsync<T>(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (response is null || !IsSuccessStatus(response))
        {
            yield break;
        }

        // Without a status to show, a success that is not the answer would read as an empty stream
        if (IsUnanswered(response))
        {
            throw await CreateUnansweredExceptionAsync<T>(response, cancellationToken).ConfigureAwait(false);
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var maxRecordLength = StreamRecordLimit.Validate(maxStreamRecordLength);

        await foreach (var item in StreamRecordReaders.ReadJsonArrayAsync<T>(stream, serializer, maxRecordLength, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    public Task<StreamingEndpointResponse<T>> BuildStreamingEndpointResponseAsync<T>(
        CancellationToken cancellationToken = default)
        => BuildStreamingEndpointResponseAsync<T>(StreamFraming.JsonArray, options: null, cancellationToken);

    public Task<StreamingEndpointResponse<T>> BuildStreamingEndpointResponseAsync<T>(
        StreamFraming framing,
        CancellationToken cancellationToken = default)
        => BuildStreamingEndpointResponseAsync<T>(framing, options: null, cancellationToken);

    public async Task<StreamingEndpointResponse<T>> BuildStreamingEndpointResponseAsync<T>(
        StreamFraming framing,
        StreamReadOptions? options,
        CancellationToken cancellationToken = default)
    {
        if (response is null)
        {
            return new StreamingEndpointResponse<T>(
                isSuccess: false,
                HttpStatusCode.InternalServerError,
                content: null,
                errorContent: null,
                httpResponse: null);
        }

        // The result owns the HTTP response; without a result, nothing else would dispose it.
        try
        {
            var maxRecordLength = StreamRecordLimit.Validate(options?.MaxRecordLength ?? maxStreamRecordLength);

            if (!Enum.IsDefined(typeof(StreamFraming), framing))
            {
                throw new ArgumentOutOfRangeException(nameof(framing), framing, "Unknown stream framing.");
            }

            if (!IsAnswer(response))
            {
                var (errorContent, errorContentObject) = await ReadErrorContentAsync(response, cancellationToken).ConfigureAwait(false);

                return new StreamingEndpointResponse<T>(
                    isSuccess: false,
                    response.StatusCode,
                    content: null,
                    errorContent,
                    httpResponse: response,
                    errorContentObject,
                    GetHeaders(response));
            }

            // What the reader of an event stream has seen is shared with the response, which hands out the last id
            var eventState = framing == StreamFraming.ServerSentEvents
                ? new ServerSentEventState()
                : null;

            var content = await ReadStreamContentAsync<T>(response, framing, maxRecordLength, options, eventState, cancellationToken).ConfigureAwait(false);

            return new StreamingEndpointResponse<T>(
                isSuccess: true,
                response.StatusCode,
                content,
                errorContent: null,
                httpResponse: response,
                errorContentObject: null,
                GetHeaders(response),
                eventState);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public Task<TResult> BuildStreamingEndpointResponseAsync<T, TResult>(
        Func<StreamingEndpointResponse<T>, TResult> factory,
        CancellationToken cancellationToken = default)
        where TResult : StreamingEndpointResponse<T>
        => BuildStreamingEndpointResponseAsync<T, TResult>(factory, StreamFraming.JsonArray, options: null, cancellationToken);

    public Task<TResult> BuildStreamingEndpointResponseAsync<T, TResult>(
        Func<StreamingEndpointResponse<T>, TResult> factory,
        StreamFraming framing,
        CancellationToken cancellationToken = default)
        where TResult : StreamingEndpointResponse<T>
        => BuildStreamingEndpointResponseAsync<T, TResult>(factory, framing, options: null, cancellationToken);

    public async Task<TResult> BuildStreamingEndpointResponseAsync<T, TResult>(
        Func<StreamingEndpointResponse<T>, TResult> factory,
        StreamFraming framing,
        StreamReadOptions? options,
        CancellationToken cancellationToken = default)
        where TResult : StreamingEndpointResponse<T>
    {
        if (factory is null)
        {
            throw new ArgumentNullException(nameof(factory));
        }

        var streamingResponse = await BuildStreamingEndpointResponseAsync<T>(framing, options, cancellationToken).ConfigureAwait(false);

        try
        {
            return factory(streamingResponse);
        }
        catch
        {
            streamingResponse.Dispose();
            throw;
        }
    }

    private async Task<IAsyncEnumerable<T?>> ReadStreamContentAsync<T>(
        HttpResponseMessage responseMessage,
        StreamFraming framing,
        int maxRecordLength,
        StreamReadOptions? options,
        ServerSentEventState? eventState,
        CancellationToken cancellationToken)
    {
        var boundary = framing == StreamFraming.MultipartMixed
            ? GetMultipartBoundary(responseMessage)
            : string.Empty;

        var stream = await responseMessage
            .Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        return framing switch
        {
            StreamFraming.JsonLines => StreamRecordReaders.ReadJsonLinesAsync<T>(stream, serializer, maxRecordLength, cancellationToken),
            StreamFraming.JsonSequence => StreamRecordReaders.ReadJsonSequenceAsync<T>(stream, serializer, maxRecordLength, cancellationToken),
            StreamFraming.ServerSentEvents => StreamRecordReaders.ReadServerSentEventsAsync(stream, json => serializer.Deserialize<T>(json), maxRecordLength, options?.ItemEventNames, options?.OnEvent, eventState ?? new ServerSentEventState(), cancellationToken),
            StreamFraming.MultipartMixed => StreamRecordReaders.ReadMultipartMixedAsync<T>(stream, boundary, serializer, maxRecordLength, cancellationToken),
            _ => StreamRecordReaders.ReadJsonArrayAsync<T>(stream, serializer, maxRecordLength, cancellationToken),
        };
    }

    private static string GetMultipartBoundary(
        HttpResponseMessage responseMessage)
    {
        var boundary = responseMessage
            .Content
            .Headers
            .ContentType?
            .Parameters
            .FirstOrDefault(x => string.Equals(x.Name, "boundary", StringComparison.OrdinalIgnoreCase))?
            .Value?
            .Trim('"');

        return string.IsNullOrWhiteSpace(boundary)
            ? throw new InvalidDataException(
                "The Content-Type of the response has no boundary parameter, which a multipart/mixed stream is split on " +
                $"(Content-Type: {responseMessage.Content.Headers.ContentType?.ToString() ?? "none"}).")
            : boundary!;
    }

    /// <summary>
    /// Error bodies are diagnostic text, so they are always read as a string regardless of media type; so is a body
    /// registered as text.
    /// </summary>
    private bool IsReadAsText(HttpResponseMessage responseMessage)
        => !IsSuccessStatus(responseMessage) ||
           UseReadAsStringFromContentDependingOnContentType(responseMessage.Content.Headers.ContentType) ||
           GetSerializer(responseMessage)?.Serializer == TextContent;

    private static bool UseReadAsStringFromContentDependingOnContentType(
        MediaTypeHeaderValue? headersContentType)
        => headersContentType?.MediaType is null ||
           headersContentType.MediaType.Contains("json", StringComparison.OrdinalIgnoreCase) ||
           headersContentType.MediaType.Contains("text", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Prefers the RFC 5987 <c>filename*</c> parameter (already decoded, e.g. <c>UTF-8''Rapport-%C3%85.pdf</c>)
    /// over the plain <c>filename</c>, which servers often send as a mangled ASCII fallback.
    /// </summary>
    private static string? GetFileName(
        ContentDispositionHeaderValue? contentDisposition)
        => string.IsNullOrEmpty(contentDisposition?.FileNameStar)
            ? contentDisposition?.FileName?.Trim('"')
            : contentDisposition!.FileNameStar;

    internal static IReadOnlyDictionary<string, IEnumerable<string>> GetHeaders(
        HttpResponseMessage responseMessage)
    {
        var headers = responseMessage.Headers.ToDictionary(h => h.Key, h => h.Value, StringComparer.OrdinalIgnoreCase);

        if (responseMessage.Content?.Headers is null)
        {
            return headers;
        }

        foreach (var item_ in responseMessage.Content.Headers)
        {
            headers[item_.Key] = item_.Value;
        }

        return headers;
    }

    /// <summary>
    /// A success that is not the answer to the request is no success: its body is read as an error body is - as text,
    /// up to the limit - and not as the operation's answer
    /// </summary>
    private async Task<EndpointResponse> BuildUnansweredResponseAsync(
        HttpResponseMessage responseMessage,
        CancellationToken cancellationToken)
    {
        var (content, _) = await ErrorContentReader
            .ReadAsync(responseMessage.Content, ErrorContentReader.Validate(maxErrorContentLength), cancellationToken)
            .ConfigureAwait(false);

        return new EndpointResponse(
            isSuccess: false,
            responseMessage.StatusCode,
            content,
            content,
            GetHeaders(responseMessage));
    }

    /// <summary>
    /// The exception for a success that is not the answer, where the response has no status to show it: its body is
    /// read as an error body is - as text, up to the limit
    /// </summary>
    private async Task<RestClientDeserializationException> CreateUnansweredExceptionAsync<T>(
        HttpResponseMessage responseMessage,
        CancellationToken cancellationToken)
    {
        var (content, _) = await ErrorContentReader
            .ReadAsync(responseMessage.Content, ErrorContentReader.Validate(maxErrorContentLength), cancellationToken)
            .ConfigureAwait(false);

        var answer = IsSentOnAsAnotherMethod(responseMessage)
            ? $"the answer to the GET a followed redirect sent the {RequestMethodStamp.Get(responseMessage.RequestMessage!)} request on as"
            : $"a page ({responseMessage.Content.Headers.ContentType?.MediaType}), where a followed redirect landed";

        return new RestClientDeserializationException(
            $"The response {(int)responseMessage.StatusCode} ({responseMessage.StatusCode}) is no answer to the request: it is {answer}. " +
            $"It is not read as a stream of {typeof(T).Name}; BuildStreamingEndpointResponseAsync returns it as an error.",
            responseMessage.StatusCode,
            content,
            typeof(T));
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "IContractSerializer is pluggable and may throw any exception; an undeserializable error body must not fail the call.")]
    private async Task<(string ErrorContent, object? ErrorContentObject)> ReadErrorContentAsync(
        HttpResponseMessage responseMessage,
        CancellationToken cancellationToken)
    {
        var (errorContent, isTruncated) = await ErrorContentReader
            .ReadAsync(responseMessage.Content, ErrorContentReader.Validate(maxErrorContentLength), cancellationToken)
            .ConfigureAwait(false);

        // An error body that was cut at the limit is no document to deserialize, and a success that is not the answer
        // is not the registered success
        var serializerInfo = isTruncated || IsUnanswered(responseMessage) ? null : GetSerializer(responseMessage);
        if (serializerInfo is null)
        {
            return (errorContent, null);
        }

        try
        {
            return (errorContent, serializerInfo.Value.Serializer.Invoke(errorContent));
        }
        catch (Exception)
        {
            // The raw text stays available in ErrorContent.
            return (errorContent, null);
        }
    }

    /// <summary>
    /// A success body is the caller's data and is read whole; an error body is read up to the limit.
    /// </summary>
    private async Task<(string Text, bool IsTruncated)> ReadTextAsync(
        HttpResponseMessage responseMessage,
        CancellationToken cancellationToken)
    {
        if (!IsSuccessStatus(responseMessage))
        {
            return await ErrorContentReader
                .ReadAsync(responseMessage.Content, ErrorContentReader.Validate(maxErrorContentLength), cancellationToken)
                .ConfigureAwait(false);
        }

        var text = await responseMessage
            .Content
            .ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);

        return (text, false);
    }

    private bool IsSuccessStatus(HttpResponseMessage responseMessage)
        => responseCodes.TryGetValue(responseMessage.StatusCode, out var isSuccess)
            ? isSuccess
            : responseMessage.IsSuccessStatusCode;

    /// <summary>
    /// A success that answers the request: not one that is a page or the answer to another method (IsUnanswered)
    /// </summary>
    private bool IsAnswer(HttpResponseMessage responseMessage)
        => IsSuccessStatus(responseMessage) &&
           !IsUnanswered(responseMessage);

    /// <summary>
    /// A success that is not the answer to the request: HttpClient follows a redirect before any handler sees it, so
    /// the answer may be one to another method the request was sent on as, or a page where the redirect landed (a
    /// sign-in, a gateway's).
    /// </summary>
    private bool IsUnanswered(HttpResponseMessage responseMessage)
        => IsSuccessStatus(responseMessage) &&
           (IsSentOnAsAnotherMethod(responseMessage) || IsUnansweredPage(responseMessage));

    /// <summary>
    /// The request was sent on as a GET where it was built with another method: that is what a followed redirect does
    /// (a POST after a 301 or 302, any method but HEAD after a 303), and a redirect does nothing else to the method. An
    /// operation that answers with a redirect of its own (a post/redirect/get) has its answer where the redirect leads.
    /// </summary>
    private bool IsSentOnAsAnotherMethod(HttpResponseMessage responseMessage)
    {
        var request = responseMessage.RequestMessage;
        if (request is null ||
            request.Method != HttpMethod.Get ||
            RequestMethodStamp.Get(request) is not { } builtMethod ||
            builtMethod == HttpMethod.Get)
        {
            return false;
        }

        return !responseCodes.Keys.Any(statusCode => (int)statusCode is >= 300 and < 400);
    }

    /// <summary>
    /// A page that no registration of the status takes. Any other media type is read as the answer, as JSON sent as
    /// text/plain is.
    /// </summary>
    private bool IsUnansweredPage(HttpResponseMessage responseMessage)
    {
        var mediaType = GetMediaTypeWithoutParameters(responseMessage.Content?.Headers.ContentType?.MediaType);

        return DeclaresPage(responseMessage, mediaType) &&
               GetPageRegistration(responseMessage.StatusCode, mediaType!) is null;
    }

    /// <summary>
    /// A page, by the headers of the answer: an answer without a body - a 204, 205 or 304, or an empty one - is no
    /// page. A body of unknown length is one: a page read as it arrives has no length yet. The answer to a HEAD is
    /// judged by its media type alone: a HEAD is followed to a sign-in page as a HEAD, its headers are those of the
    /// body it would have, and its length tells nothing - a page that sends none reads as 0 once the answer is
    /// buffered.
    /// </summary>
    private static bool DeclaresPage(
        HttpResponseMessage responseMessage,
        string? mediaType)
        => mediaType is not null &&
           IsPage(mediaType) &&
           responseMessage.StatusCode is not (HttpStatusCode.NoContent or HttpStatusCode.ResetContent or HttpStatusCode.NotModified) &&
           (responseMessage.RequestMessage?.Method == HttpMethod.Head || responseMessage.Content!.Headers.ContentLength != 0);

    private static bool IsPage(string mediaType)
        => string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A registration that takes a page: the one for the page's media type, whatever it is; else the status's own
    /// registration, as text; else one for a range that includes it (text/*, then */*) and keeps the page as text or
    /// as a file - the same order as for any other media type. Null when none does.
    /// </summary>
    private (ContentSerializerDelegate Serializer, Type TargetType)? GetPageRegistration(
        HttpStatusCode statusCode,
        string mediaType)
        => GetMediaTypeRegistration(statusCode, mediaType) ??
           GetStatusTextRegistration(statusCode) ??
           GetRangeRegistration(statusCode, mediaType, pageOnly: true);

    private (ContentSerializerDelegate Serializer, Type TargetType)? GetStatusTextRegistration(
        HttpStatusCode statusCode)
        => GetStatusRegistration(statusCode) is { Serializer: var forStatusCode } registration && forStatusCode == TextContent
            ? registration
            : null;

    private (ContentSerializerDelegate Serializer, Type TargetType)? GetStatusRegistration(
        HttpStatusCode statusCode)
        => responseSerializers.TryGetValue(statusCode, out var forStatusCode)
            ? forStatusCode
            : null;

    private (ContentSerializerDelegate Serializer, Type TargetType)? GetMediaTypeRegistration(
        HttpStatusCode statusCode,
        string? mediaType)
        => mediaType is not null &&
           mediaTypeSerializers.TryGetValue(statusCode, out var byMediaType) &&
           byMediaType.TryGetValue(mediaType, out var forMediaType)
            ? forMediaType
            : null;

    /// <summary>
    /// The registration for the most specific range that includes the media type: text/* for text/plain, then */*.
    /// For a page, only one that keeps it as text or as a file: a model is no page.
    /// </summary>
    private (ContentSerializerDelegate Serializer, Type TargetType)? GetRangeRegistration(
        HttpStatusCode statusCode,
        string? mediaType,
        bool pageOnly)
    {
        if (mediaType is null ||
            !mediaTypeSerializers.TryGetValue(statusCode, out var byMediaType))
        {
            return null;
        }

        var slash = mediaType.AsSpan().IndexOf('/');

        if (slash > 0 &&
            byMediaType.TryGetValue(GetTypeRange(mediaType, slash), out var forType) &&
            (!pageOnly || TakesPage(forType)))
        {
            return forType;
        }

        return byMediaType.TryGetValue("*/*", out var forAny) && (!pageOnly || TakesPage(forAny))
            ? forAny
            : null;
    }

    /// <summary>
    /// The range of the type of a media type: "text/*" of "text/plain"
    /// </summary>
    private static string GetTypeRange(
        string mediaType,
        int slash)
#if NET
        => string.Concat(mediaType.AsSpan(0, slash), "/*");
#else
        => mediaType.Substring(0, slash) + "/*";
#endif

    private static bool TakesPage(
        (ContentSerializerDelegate Serializer, Type TargetType) registration)
        => registration.Serializer == TextContent ||
           registration.Serializer == EmptyContent;

    /// <summary>
    /// The media type of a registration and of a response, without its parameters: "application/problem+json" of
    /// "application/problem+json; charset=utf-8". Null when there is none.
    /// </summary>
    private static string? GetMediaTypeWithoutParameters(string? mediaType)
    {
        if (mediaType is null)
        {
            return null;
        }

        var parameters = mediaType.AsSpan().IndexOf(';');
        var name = (parameters < 0 ? mediaType : mediaType.Substring(0, parameters)).Trim();

        return name.Length == 0
            ? null
            : name;
    }

    /// <summary>
    /// The registration for the response: the one for its status and media type; else the one for its status; else
    /// the one for its status and the most specific range of media types that includes it (text/*, then */*); else -
    /// for an error only - the default. A success page is read only by a registration that takes it
    /// (GetPageRegistration); an error page by one of those first, then as any other error body.
    /// </summary>
    private (ContentSerializerDelegate Serializer, Type TargetType)? GetSerializer(
        HttpResponseMessage responseMessage)
    {
        var statusCode = responseMessage.StatusCode;
        var mediaType = GetMediaTypeWithoutParameters(responseMessage.Content?.Headers.ContentType?.MediaType);
        var isSuccess = IsSuccessStatus(responseMessage);

        if (DeclaresPage(responseMessage, mediaType))
        {
            var forPage = GetPageRegistration(statusCode, mediaType!);

            if (forPage is not null || isSuccess)
            {
                return forPage;
            }
        }

        var registration = GetMediaTypeRegistration(statusCode, mediaType) ??
                           GetStatusRegistration(statusCode) ??
                           GetRangeRegistration(statusCode, mediaType, pageOnly: false);

        if (registration is not null)
        {
            return registration;
        }

        return isSuccess
            ? null
            : defaultErrorSerializer;
    }

    private (ContentSerializerDelegate Serializer, Type TargetType) CreateTypedSerializer<T>()
        => (
            content => string.IsNullOrWhiteSpace(content)
                ? null
                : serializer.Deserialize<T>(content),
            typeof(T));

    private IMessageResponseBuilder AddEmptyResponse(
        HttpStatusCode statusCode,
        bool isSuccess)
    {
        responseSerializers[statusCode] = EmptySerializer;
        responseCodes[statusCode] = isSuccess;

        return this;
    }

    private IMessageResponseBuilder AddTypedResponse<T>(
        HttpStatusCode statusCode,
        bool isSuccess)
    {
        responseSerializers[statusCode] = CreateTypedSerializer<T>();
        responseCodes[statusCode] = isSuccess;

        return this;
    }

    private IMessageResponseBuilder AddTypedResponse<T>(
        HttpStatusCode statusCode,
        string mediaType,
        bool isSuccess)
        => AddMediaTypeResponse(statusCode, mediaType, CreateTypedSerializer<T>(), isSuccess);

    private IMessageResponseBuilder AddMediaTypeResponse(
        HttpStatusCode statusCode,
        string mediaType,
        (ContentSerializerDelegate Serializer, Type TargetType) serializerInfo,
        bool isSuccess)
    {
        var name = GetMediaTypeWithoutParameters(mediaType)
            ?? throw new ArgumentException("A media type is required, e.g. application/json.", nameof(mediaType));

        if (!mediaTypeSerializers.TryGetValue(statusCode, out var byMediaType))
        {
            byMediaType = new Dictionary<string, (ContentSerializerDelegate Serializer, Type TargetType)>(StringComparer.OrdinalIgnoreCase);
            mediaTypeSerializers[statusCode] = byMediaType;
        }

        byMediaType[name] = serializerInfo;
        responseCodes[statusCode] = isSuccess;

        return this;
    }

    private IMessageResponseBuilder AddTextResponse(
        HttpStatusCode statusCode,
        bool isSuccess)
    {
        responseSerializers[statusCode] = TextSerializer;
        responseCodes[statusCode] = isSuccess;

        return this;
    }
}
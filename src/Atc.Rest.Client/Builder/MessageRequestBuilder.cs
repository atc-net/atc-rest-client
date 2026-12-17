namespace Atc.Rest.Client.Builder;

internal class MessageRequestBuilder : IMessageRequestBuilder
{
    private readonly string template;
    private readonly IContractSerializer serializer;
    private readonly Dictionary<string, string> pathMapper;
    private readonly Dictionary<string, string> headerMapper;
    private readonly Dictionary<string, string> queryMapper;
    private readonly List<(string Name, string Value, string? ContentType)> formFields;
    private readonly List<KeyValuePair<string?, string?>> urlEncodedFormFields;
    private readonly List<(Stream Stream, string Name, string FileName, string? ContentType)> streamFiles;
    private string? content;
    private string contentMediaType = "application/json";
    private List<IFileContent>? contentFormFiles;
    private (Stream Stream, string ContentType)? binaryContent;
    private Func<HttpContent>? streamedContent;
    private bool hasUrlEncodedForm;

    public MessageRequestBuilder(
        string pathTemplate,
        IContractSerializer serializer)
    {
        this.template = pathTemplate ?? throw new ArgumentNullException(nameof(pathTemplate));
        this.serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        pathMapper = new Dictionary<string, string>(StringComparer.Ordinal);
        headerMapper = new Dictionary<string, string>(StringComparer.Ordinal);
        queryMapper = new Dictionary<string, string>(StringComparer.Ordinal);
        formFields = [];
        urlEncodedFormFields = [];
        streamFiles = [];
        WithHeaderParameter("accept", "application/json");
    }

    /// <inheritdoc />
    public HttpCompletionOption HttpCompletionOption { get; private set; } = HttpCompletionOption.ResponseContentRead;

    [SuppressMessage("Microsoft.Reliability", "CA2000:Dispose objects before losing scope", Justification = "OK - Content ownership transfers to HttpRequestMessage.")]
    public HttpRequestMessage Build(HttpMethod method)
    {
        var message = new HttpRequestMessage
        {
            RequestUri = BuildRequestUri(),
            Method = method,
        };

        // A followed redirect may send the request on as another method: the response builder compares the two
        RequestMethodStamp.Set(message, method);

        foreach (var parameter in headerMapper)
        {
            message.Headers.Add(parameter.Key, parameter.Value);
        }

        message.Content = BuildContent(message);

        return message;
    }

    private HttpContent? BuildContent(HttpRequestMessage message)
    {
        if (hasUrlEncodedForm)
        {
            if (content is not null ||
                binaryContent.HasValue ||
                streamedContent is not null ||
                streamFiles.Count > 0 ||
                formFields.Count > 0 ||
                contentFormFiles is not null)
            {
                throw new InvalidOperationException("URL-encoded form fields cannot be combined with another request body.");
            }

            return new FormUrlEncodedContent(urlEncodedFormFields);
        }

        if (streamedContent is not null)
        {
            return streamedContent();
        }

        if (content is not null)
        {
            return BuildJsonContent();
        }

        if (binaryContent.HasValue)
        {
            return BuildBinaryContent();
        }

        if (streamFiles.Count > 0 || formFields.Count > 0)
        {
            return BuildMultipartContent();
        }

        if (contentFormFiles is not null)
        {
            return BuildFormFileContent(message);
        }

        return null;
    }

    private HttpContent BuildJsonContent()
    {
        var stringContent = new StringContent(content!);
        stringContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentMediaType);
        return stringContent;
    }

    private HttpContent BuildBinaryContent()
    {
        var streamContent = new StreamContent(binaryContent!.Value.Stream);
        streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(binaryContent.Value.ContentType);
        return streamContent;
    }

    [SuppressMessage("Microsoft.Reliability", "CA2000:Dispose objects before losing scope", Justification = "Content ownership transfers to MultipartFormDataContent.")]
    private HttpContent BuildMultipartContent()
    {
        var formDataContent = new MultipartFormDataContent();

        foreach (var formField in formFields)
        {
            var stringContent = new StringContent(formField.Value);

            if (formField.ContentType is not null)
            {
                var mediaType = MediaTypeHeaderValue.Parse(formField.ContentType);

                // StringContent writes UTF-8, so say so unless the caller named a charset.
                mediaType.CharSet ??= "utf-8";
                stringContent.Headers.ContentType = mediaType;
            }

            formDataContent.Add(stringContent, formField.Name);
        }

        foreach (var file in streamFiles)
        {
            var streamContent = new StreamContent(file.Stream);

            if (file.ContentType is not null)
            {
                streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(file.ContentType);
            }

            formDataContent.Add(streamContent, file.Name, file.FileName);
        }

        return formDataContent;
    }

    [SuppressMessage("Microsoft.Reliability", "CA2000:Dispose objects before losing scope", Justification = "Content ownership transfers to MultipartFormDataContent.")]
    private HttpContent BuildFormFileContent(HttpRequestMessage message)
    {
        var formDataContent = new MultipartFormDataContent();

        foreach (var fileContent in contentFormFiles!)
        {
            byte[] bytes;

            using (var stream = fileContent.OpenReadStream())
            {
                using var memoryStream = new MemoryStream();
                stream.CopyTo(memoryStream);
                bytes = memoryStream.ToArray();
            }

            var bytesContent = new ByteArrayContent(bytes);

            if (fileContent.ContentType is not null)
            {
                bytesContent.Headers.ContentType = MediaTypeHeaderValue.Parse(fileContent.ContentType);
            }

            formDataContent.Add(bytesContent, "Request", fileContent.FileName);
        }

        message.Headers.Remove("accept");
        message.Headers.Add("accept", "application/octet-stream");

        return formDataContent;
    }

    public IMessageRequestBuilder WithBody<TBody>(TBody body)
    {
        if (body is null)
        {
            throw new ArgumentNullException(nameof(body));
        }

        switch (body)
        {
            case IFileContent fileContent:
                contentFormFiles = [fileContent];
                break;
            case List<IFileContent> fileContents:
                contentFormFiles = new List<IFileContent>(fileContents);
                break;
            case Stream stream:
                // A stream can't be serialized; send it as-is, like WithBinaryBody.
                WithBinaryBody(stream);
                break;
            default:
                // Duck-typing of file-like bodies (IFormFile, IBrowserFile) looks up members by reflection.
                // It follows the reflection-based serialization switch, so trimmed and Native AOT apps,
                // where that switch is off, must pass an IFileContent instead.
                if (JsonSerializer.IsReflectionEnabledByDefault &&
                    TryWrapAsFileContents(body, out var wrapped))
                {
                    contentFormFiles = wrapped;
                }
                else
                {
                    content = serializer.Serialize(body);
                }

                break;
        }

        return this;
    }

    public IMessageRequestBuilder WithBody<TBody>(
        TBody body,
        string contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException($"'{nameof(contentType)}' cannot be null or whitespace", nameof(contentType));
        }

        // Fail at the call, not at Build, for a malformed media type.
        _ = MediaTypeHeaderValue.Parse(contentType);

        if (body is Stream stream and not IFileContent)
        {
            return WithBinaryBody(stream, contentType);
        }

        WithBody(body);
        contentMediaType = contentType;
        return this;
    }

    public IMessageRequestBuilder WithBinaryBody(
        Stream stream,
        string? contentType = null)
    {
        if (stream is null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        binaryContent = (stream, contentType ?? "application/octet-stream");
        return this;
    }

    public IMessageRequestBuilder WithStreamedBody<T>(
        IAsyncEnumerable<T> records,
        string contentType = "application/jsonl")
    {
        if (records is null)
        {
            throw new ArgumentNullException(nameof(records));
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException($"'{nameof(contentType)}' cannot be null or whitespace", nameof(contentType));
        }

        var mediaType = MediaTypeHeaderValue.Parse(contentType).MediaType;
        if (!StreamedRequestFraming.IsJsonLines(mediaType) &&
            !StreamedRequestFraming.IsJsonSequence(mediaType))
        {
            throw new ArgumentException(
                $"'{contentType}' is not a stream of records: use a JSON Lines media type (application/jsonl, application/x-ndjson, application/x-jsonlines) or a JSON Text Sequence media type (application/json-seq, +json-seq).",
                nameof(contentType));
        }

        streamedContent = () => new StreamedRequestContent<T>(records, serializer, contentType);
        return this;
    }

    public IMessageRequestBuilder WithPathParameter(
        string name,
        object? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        var wireValue = value is null
            ? null
            : WireValueFormatter.ToWireString(value);
        if (string.IsNullOrWhiteSpace(wireValue))
        {
            throw new ArgumentException($"'{nameof(value)}' cannot be null or whitespace", nameof(value));
        }

        pathMapper[name] = wireValue!;

        return this;
    }

    public IMessageRequestBuilder WithHeaderParameter(
        string name,
        object? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is null)
        {
            return this;
        }

        headerMapper[name] = WireValueFormatter.ToWireString(value);

        return this;
    }

    public IMessageRequestBuilder WithQueryParameter(
        string name,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is not null)
        {
            queryMapper[name] = value;
        }

        return this;
    }

    public IMessageRequestBuilder WithQueryParameter(
        string name,
        IEnumerable? values)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (values is null)
        {
            return this;
        }

        var escapedName = Uri.EscapeDataString(name);
        var sb = new StringBuilder();

        foreach (var value in values.OfType<object>())
        {
            var wireValue = Uri.EscapeDataString(WireValueFormatter.ToWireString(value));
            sb.Append(sb.Length == 0
                ? wireValue
                : $"&{escapedName}={wireValue}");
        }

        if (sb.Length > 0)
        {
            // The "#" prefix marks this value as pre-encoded to prevent double-encoding
            // in BuildQueryKeyEqualValue(). Array values are already URI-escaped here,
            // so they should be emitted as-is when building the query string. The key is stored escaped too.
            queryMapper["#" + escapedName] = sb.ToString();
        }

        return this;
    }

    public IMessageRequestBuilder WithQueryParameter(
        string name,
        object? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is null)
        {
            return this;
        }

        queryMapper[name] = WireValueFormatter.ToWireString(value);

        return this;
    }

    private Uri BuildRequestUri()
    {
        var urlBuilder = new StringBuilder();

        urlBuilder.Append(template);

        foreach (var parameter in pathMapper)
        {
            urlBuilder.Replace($"{{{parameter.Key}}}", Uri.EscapeDataString(parameter.Value));
        }

        if (queryMapper.Count == 0)
        {
            return new Uri(urlBuilder.ToString(), UriKind.RelativeOrAbsolute);
        }

        urlBuilder.Append('?');
        urlBuilder.Append(string.Join("&", queryMapper.Select(BuildQueryKeyEqualValue)));

        return new Uri(urlBuilder.ToString(), UriKind.RelativeOrAbsolute);
    }

    /// <summary>
    /// Builds a "key=value" query string segment from a key-value pair.
    /// </summary>
    /// <remarks>
    /// The key is always URI-encoded, so a name such as <c>filter[name]</c> (an OpenAPI deepObject)
    /// or one with <c>&amp;</c>, <c>=</c>, <c>#</c> or a space stays one key.
    /// Keys prefixed with "#" indicate a pre-encoded key and values (used for array parameters).
    /// These values are emitted as-is without additional URI encoding.
    /// Regular keys have their values URI-encoded to ensure proper escaping.
    /// </remarks>
    private static string BuildQueryKeyEqualValue(
        KeyValuePair<string, string> pair)
        => pair.Key.StartsWith("#", StringComparison.Ordinal)
            ? $"{pair.Key.Substring(1)}={pair.Value}"
            : $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}";

    public IMessageRequestBuilder WithFile(
        Stream stream,
        string name,
        string fileName,
        string? contentType = null)
    {
        if (stream is null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException($"'{nameof(fileName)}' cannot be null or whitespace", nameof(fileName));
        }

        streamFiles.Add((stream, name, fileName, contentType));
        return this;
    }

    public IMessageRequestBuilder WithFiles(
        IEnumerable<(Stream Stream, string Name, string FileName, string? ContentType)> files)
    {
        if (files is null)
        {
            throw new ArgumentNullException(nameof(files));
        }

        foreach (var file in files)
        {
            WithFile(file.Stream, file.Name, file.FileName, file.ContentType);
        }

        return this;
    }

    public IMessageRequestBuilder WithFormField(
        string name,
        string value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        formFields.Add((name, value, ContentType: null));
        return this;
    }

    public IMessageRequestBuilder WithFormField(
        string name,
        string value,
        string contentType)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException($"'{nameof(contentType)}' cannot be null or whitespace", nameof(contentType));
        }

        // Fail at the call, not at Build, for a malformed media type.
        _ = MediaTypeHeaderValue.Parse(contentType);

        formFields.Add((name, value, contentType));
        return this;
    }

    public IMessageRequestBuilder WithFormJsonField<TValue>(
        string name,
        TValue value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        // An explicit null is a value: the JSON literal null.
        var json = value is null
            ? "null"
            : serializer.Serialize(value);

        return WithFormField(name, json, "application/json");
    }

    public IMessageRequestBuilder WithUrlEncodedFormField(
        string name,
        string value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{nameof(name)}' cannot be null or whitespace", nameof(name));
        }

        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        urlEncodedFormFields.Add(new KeyValuePair<string?, string?>(name, value));
        hasUrlEncodedForm = true;
        return this;
    }

    public IMessageRequestBuilder WithUrlEncodedForm(
        IEnumerable<KeyValuePair<string, string>> fields)
    {
        if (fields is null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        foreach (var field in fields)
        {
            WithUrlEncodedFormField(field.Key, field.Value);
        }

        hasUrlEncodedForm = true;
        return this;
    }

    public IMessageRequestBuilder WithHttpCompletionOption(
        HttpCompletionOption completionOption)
    {
        HttpCompletionOption = completionOption;
        return this;
    }

    private static bool TryWrapAsFileContents(
        object obj,
        [NotNullWhen(true)] out List<IFileContent>? fileContents)
    {
        if (TryWrapAsFileContent(obj, out var wrapped))
        {
            fileContents = [wrapped];
            return true;
        }

        return TryWrapAsFileContentList(obj, out fileContents);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Only reached when reflection-based serialization is enabled; the feature switch removes this call in trimmed apps.")]
    private static bool TryWrapAsFileContent(
        object obj,
        [NotNullWhen(true)] out IFileContent? fileContent)
    {
        fileContent = null;

        var type = obj.GetType();

        var fileNameProp = type.GetProperty("FileName", typeof(string))
                           ?? type.GetProperty("Name", typeof(string));
        if (fileNameProp is null)
        {
            return false;
        }

        var openReadStreamMethod = FindOpenReadStreamMethod(type);
        if (openReadStreamMethod is null)
        {
            return false;
        }

        var contentTypeProp = type.GetProperty("ContentType", typeof(string));

        fileContent = new ReflectedFileContent(obj, fileNameProp, contentTypeProp, openReadStreamMethod);
        return true;
    }

    private static bool TryWrapAsFileContentList(
        object obj,
        [NotNullWhen(true)] out List<IFileContent>? fileContents)
    {
        fileContents = null;

        if (obj is not IEnumerable enumerable)
        {
            return false;
        }

        List<IFileContent>? result = null;

        foreach (var item in enumerable)
        {
            if (item is null || !TryWrapAsFileContent(item, out var wrapped))
            {
                return false;
            }

            result ??= [];
            result.Add(wrapped);
        }

        if (result is null or { Count: 0 })
        {
            return false;
        }

        fileContents = result;
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Only reached when reflection-based serialization is enabled; the feature switch removes this call in trimmed apps.")]
    private static MethodInfo? FindOpenReadStreamMethod(Type type)
    {
        // Prefer parameterless OpenReadStream() (matches IFormFile)
        var method = type.GetMethod("OpenReadStream", Type.EmptyTypes);
        if (method is not null && typeof(Stream).IsAssignableFrom(method.ReturnType))
        {
            return method;
        }

        // Fall back to OpenReadStream where all parameters are optional (matches IBrowserFile)
        foreach (var candidate in type.GetMethods())
        {
            if (!string.Equals(candidate.Name, "OpenReadStream", StringComparison.Ordinal))
            {
                continue;
            }

            if (!typeof(Stream).IsAssignableFrom(candidate.ReturnType))
            {
                continue;
            }

            var parameters = candidate.GetParameters();
            if (parameters.Length > 0 && parameters.All(p => p.IsOptional))
            {
                return candidate;
            }
        }

        return null;
    }
}
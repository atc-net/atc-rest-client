namespace Atc.Rest.Client.AotSample;

/// <summary>
/// Exercises the Atc.Rest.Client features that depend on reflection or JSON metadata,
/// so a Native AOT build of this app shows whether they survive trimming and AOT compilation.
/// </summary>
public sealed class AotChecks
{
    private const string OrderJson = """{"id":7,"title":"Desk","status":"shipped","priority":3,"optionalPriority":null}""";

    private static readonly Order SampleOrder = new(7, "Desk", OrderStatus.Open, Priority.Medium, Priority.High);

    private readonly IContractSerializer serializer;
    private readonly IHttpMessageFactory messageFactory;

    public AotChecks(
        IContractSerializer serializer,
        IHttpMessageFactory messageFactory)
    {
        this.serializer = serializer;
        this.messageFactory = messageFactory;
    }

    public async Task<int> RunAsync()
    {
        var checks = new (string Name, Func<Task> Check)[]
        {
            ("JSON body is serialized through the JsonSerializerContext", CheckJsonBodyAsync),
            ("Deserialize<T>(string)", () => Run(CheckDeserializeGeneric)),
            ("Deserialize<T>(byte[])", () => Run(CheckDeserializeBytes)),
            ("Deserialize(string, Type)", () => Run(CheckDeserializeByType)),
            ("DeserializeAsyncEnumerable<T>", CheckDeserializeAsyncEnumerableAsync),
            ("Response builder deserializes the success content", CheckResponseBuilderAsync),
            ("A type outside the context throws NotSupportedException", () => Run(CheckUnregisteredTypeThrows)),
            ("Options without a resolver throw a clear InvalidOperationException", () => Run(CheckOptionsWithoutResolverThrow)),
            ("Path parameter enum uses [EnumMember]", () => Run(CheckPathEnum)),
            ("Header parameter enum uses [EnumMember]", () => Run(CheckHeaderEnum)),
            ("Query enum uses [JsonStringEnumMemberName]", () => Run(CheckQueryJsonStringEnumMemberName)),
            ("Query array of a JsonNumberEnumConverter enum writes numbers", () => Run(CheckQueryNumberEnumArray)),
            ("Query DateOnly and decimal are culture-independent", () => Run(CheckQueryInvariantValues)),
            ("bool path, query and header values are lowercase", () => Run(CheckBoolValues)),
            ("IFileContent body is sent as multipart", () => Run(CheckFileContentBody)),
            ("Stream body is sent as binary, not serialized", () => Run(CheckStreamBody)),
            ("Repeated multipart form fields are all sent", CheckRepeatedFormFieldsAsync),
            ("URL-encoded form body", CheckUrlEncodedFormAsync),
            ("Empty URL-encoded form is still sent as a form", CheckEmptyUrlEncodedFormAsync),
            ("Stream of a JSON array", () => CheckStreamAsync(StreamFraming.JsonArray, "application/json", $"[{OrderJson},{OrderJson}]")),
            ("Stream of JSON Lines", () => CheckStreamAsync(StreamFraming.JsonLines, "application/jsonl", $"{OrderJson}\n{OrderJson}\n")),
            ("Stream of a JSON text sequence", () => CheckStreamAsync(StreamFraming.JsonSequence, "application/json-seq", $"\u001e{OrderJson}\n\u001e{OrderJson}\n")),
            ("Stream of server-sent events", () => CheckStreamAsync(StreamFraming.ServerSentEvents, "text/event-stream", $": keep-alive\n\ndata: {OrderJson}\n\nevent: ping\ndata: ping\n\ndata: {OrderJson}\n\n")),
            ("Stream of multipart/mixed", () => CheckStreamAsync(StreamFraming.MultipartMixed, "multipart/mixed; boundary=b", $"--b\r\nContent-Type: application/json\r\n\r\n{OrderJson}\r\n--b\r\n\r\n{OrderJson}\r\n--b--\r\n")),
            ("Streamed response has the typed error and the headers", CheckStreamErrorAsync),
            ("Streamed response is built as a result class", CheckStreamResultFactoryAsync),
            ("A stream record past the limit throws InvalidDataException", CheckStreamRecordLimitAsync),
            ("Response headers are found in any casing", CheckResponseHeaderCasingAsync),
            ("A default error response is typed, or without a type", CheckDefaultErrorResponseAsync),
            ("Server-sent events hand out the id, the name and the retry time", CheckServerSentEventInfoAsync),
            ("Server-sent events read with a deserializer of the caller's own keep the last id", CheckServerSentEventReaderAsync),
        };

        var failures = 0;

        foreach (var (name, check) in checks)
        {
            try
            {
                await check().ConfigureAwait(false);
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failures++;
                Console.WriteLine($"FAIL  {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine(failures == 0
            ? $"All {checks.Length} checks passed."
            : $"{failures} of {checks.Length} checks failed.");

        return failures == 0 ? 0 : 1;
    }

    private static Task Run(Action check)
    {
        check();
        return Task.CompletedTask;
    }

    private static void Expect<T>(
        T actual,
        T expected)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
        {
            throw new InvalidOperationException($"expected '{expected}', got '{actual}'");
        }
    }

    private static void ExpectContains(
        string actual,
        string expected)
    {
        if (!actual.Contains(expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"expected '{actual}' to contain '{expected}'");
        }
    }

    private async Task CheckJsonBodyAsync()
    {
        using var request = messageFactory
            .FromTemplate("/orders")
            .WithBody(SampleOrder)
            .Build(HttpMethod.Post);

        var body = await request.Content!.ReadAsStringAsync().ConfigureAwait(false);

        ExpectContains(body, "\"title\": \"Desk\"");
        ExpectContains(body, "\"status\": \"open\"");
        ExpectContains(body, "\"priority\": 2");
        ExpectContains(body, "\"optionalPriority\": 3");
    }

    private void CheckDeserializeGeneric()
        => Expect(
            serializer.Deserialize<Order>(OrderJson),
            new Order(7, "Desk", OrderStatus.Shipped, Priority.High, OptionalPriority: null));

    private void CheckDeserializeBytes()
        => Expect(
            serializer.Deserialize<Order>(Encoding.UTF8.GetBytes(OrderJson)),
            new Order(7, "Desk", OrderStatus.Shipped, Priority.High, OptionalPriority: null));

    private void CheckDeserializeByType()
        => Expect(
            serializer.Deserialize(OrderJson, typeof(Order)),
            (object)new Order(7, "Desk", OrderStatus.Shipped, Priority.High, OptionalPriority: null));

    private async Task CheckDeserializeAsyncEnumerableAsync()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"[{OrderJson},{OrderJson}]"));

        var count = 0;

        await foreach (var order in serializer.DeserializeAsyncEnumerable<Order>(stream).ConfigureAwait(false))
        {
            Expect(order?.Title, "Desk");
            count++;
        }

        Expect(count, 2);
    }

    private async Task CheckResponseBuilderAsync()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(OrderJson, Encoding.UTF8, "application/json"),
        };

        var result = await messageFactory
            .FromResponse(response)
            .AddSuccessResponse<Order>(HttpStatusCode.OK)
            .BuildResponseAsync<Order>(CancellationToken.None)
            .ConfigureAwait(false);

        Expect(result.SuccessContent?.Status, OrderStatus.Shipped);
    }

    private void CheckUnregisteredTypeThrows()
    {
        try
        {
            serializer.Deserialize<UnregisteredModel>("""{"value":"x"}""");
        }
        catch (NotSupportedException)
        {
            return;
        }

        throw new InvalidOperationException("expected NotSupportedException, but deserialization succeeded");
    }

    private static void CheckOptionsWithoutResolverThrow()
    {
        try
        {
            _ = new DefaultJsonContractSerializer(new JsonSerializerOptions());
        }
        catch (InvalidOperationException ex)
        {
            ExpectContains(ex.Message, "TypeInfoResolverChain");
            return;
        }

        throw new InvalidOperationException("expected InvalidOperationException");
    }

    private void CheckPathEnum()
    {
        using var request = messageFactory
            .FromTemplate("/orders/{status}")
            .WithPathParameter("status", OrderStatus.Shipped)
            .Build(HttpMethod.Get);

        Expect(request.RequestUri!.OriginalString, "/orders/shipped");
    }

    private void CheckHeaderEnum()
    {
        using var request = messageFactory
            .FromTemplate("/orders")
            .WithHeaderParameter("x-status", OrderStatus.Open)
            .Build(HttpMethod.Get);

        Expect(string.Join(",", request.Headers.GetValues("x-status")), "open");
    }

    private void CheckQueryJsonStringEnumMemberName()
    {
        using var request = messageFactory
            .FromTemplate("/contacts")
            .WithQueryParameter("channel", ContactChannel.Email)
            .Build(HttpMethod.Get);

        Expect(request.RequestUri!.OriginalString, "/contacts?channel=e-mail");
    }

    private void CheckQueryNumberEnumArray()
    {
        using var request = messageFactory
            .FromTemplate("/orders")
            .WithQueryParameter("priorities", new[] { Priority.Medium, Priority.High })
            .Build(HttpMethod.Get);

        Expect(request.RequestUri!.OriginalString, "/orders?priorities=2&priorities=3");
    }

    private void CheckQueryInvariantValues()
    {
        using var request = messageFactory
            .FromTemplate("/orders")
            .WithQueryParameter("day", new DateOnly(1990, 2, 28))
            .WithQueryParameter("amount", 1.5m)
            .Build(HttpMethod.Get);

        Expect(request.RequestUri!.OriginalString, "/orders?day=1990-02-28&amount=1.5");
    }

    private void CheckBoolValues()
    {
        using var request = messageFactory
            .FromTemplate("/flags/{flag}")
            .WithPathParameter("flag", true)
            .WithQueryParameter("list", new[] { true, false })
            .WithHeaderParameter("x-flag", false)
            .Build(HttpMethod.Get);

        Expect(request.RequestUri!.OriginalString, "/flags/true?list=true&list=false");
        Expect(string.Join(",", request.Headers.GetValues("x-flag")), "false");
    }

    private void CheckStreamBody()
    {
        using var stream = new MemoryStream([1, 2, 3]);
        using var request = messageFactory
            .FromTemplate("/files")
            .WithBody(stream, "image/png")
            .Build(HttpMethod.Put);

        Expect(request.Content is StreamContent, expected: true);
        Expect(request.Content!.Headers.ContentType!.MediaType, "image/png");
    }

    private void CheckFileContentBody()
    {
        using var request = messageFactory
            .FromTemplate("/files")
            .WithBody(new SampleFile("report.pdf", "application/pdf", [1, 2, 3]))
            .Build(HttpMethod.Post);

        Expect(request.Content is MultipartFormDataContent, expected: true);
    }

    private async Task CheckRepeatedFormFieldsAsync()
    {
        using var request = messageFactory
            .FromTemplate("/forms")
            .WithFormField("items", "finance")
            .WithFormField("items", "q3")
            .Build(HttpMethod.Post);

        var body = await request.Content!.ReadAsStringAsync().ConfigureAwait(false);

        ExpectContains(body, "finance");
        ExpectContains(body, "q3");
    }

    private async Task CheckUrlEncodedFormAsync()
    {
        using var request = messageFactory
            .FromTemplate("/connect/token")
            .WithUrlEncodedFormField("grant_type", "client_credentials")
            .WithUrlEncodedFormField("scope", "orders.read")
            .WithUrlEncodedFormField("scope", "orders.write")
            .Build(HttpMethod.Post);

        var body = await request.Content!.ReadAsStringAsync().ConfigureAwait(false);

        Expect(body, "grant_type=client_credentials&scope=orders.read&scope=orders.write");
    }

    private async Task CheckEmptyUrlEncodedFormAsync()
    {
        using var request = messageFactory
            .FromTemplate("/search")
            .WithUrlEncodedForm([])
            .Build(HttpMethod.Post);

        var body = await request.Content!.ReadAsStringAsync().ConfigureAwait(false);

        Expect(request.Content.Headers.ContentType!.MediaType, "application/x-www-form-urlencoded");
        Expect(body, string.Empty);
    }

    private static HttpResponseMessage CreateResponse(
        HttpStatusCode statusCode,
        string contentType,
        string body)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)),
        };
        response.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        response.Headers.TryAddWithoutValidation("x-rate-limit", "5");
        return response;
    }

    private async Task CheckStreamAsync(
        StreamFraming framing,
        string contentType,
        string body)
    {
        using var response = CreateResponse(HttpStatusCode.OK, contentType, body);
        using var result = await messageFactory
            .FromResponse(response)
            .BuildStreamingEndpointResponseAsync<Order>(framing)
            .ConfigureAwait(false);

        Expect(result.IsSuccess, expected: true);

        var count = 0;

        await foreach (var order in result.Content!.ConfigureAwait(false))
        {
            Expect(order?.Status, OrderStatus.Shipped);
            count++;
        }

        Expect(count, 2);
    }

    private async Task CheckStreamErrorAsync()
    {
        using var response = CreateResponse(HttpStatusCode.NotFound, "application/json", OrderJson);
        using var result = await messageFactory
            .FromResponse(response)
            .AddErrorResponse<Order>(HttpStatusCode.NotFound)
            .BuildStreamingEndpointResponseAsync<Order>(StreamFraming.JsonLines)
            .ConfigureAwait(false);

        Expect(result.IsSuccess, expected: false);
        Expect(result.ErrorContent, OrderJson);
        Expect((result.ErrorContentObject as Order)?.Title, "Desk");
        Expect(string.Join(",", result.Headers["X-Rate-Limit"]), "5");
    }

    private async Task CheckStreamResultFactoryAsync()
    {
        using var response = CreateResponse(HttpStatusCode.NotFound, "application/json", OrderJson);
        using var result = await messageFactory
            .FromResponse(response)
            .AddErrorResponse<Order>(HttpStatusCode.NotFound)
            .BuildStreamingEndpointResponseAsync<Order, OrderStreamResult>(x => new OrderStreamResult(x), StreamFraming.ServerSentEvents)
            .ConfigureAwait(false);

        Expect(result.IsNotFound, expected: true);
        Expect(result.NotFoundContent.Title, "Desk");
    }

    private async Task CheckStreamRecordLimitAsync()
    {
        using var response = CreateResponse(HttpStatusCode.OK, "application/jsonl", $"{OrderJson}\n");
        using var result = await messageFactory
            .FromResponse(response)
            .BuildStreamingEndpointResponseAsync<Order>(StreamFraming.JsonLines, new StreamReadOptions { MaxRecordLength = 16 })
            .ConfigureAwait(false);

        try
        {
            await foreach (var order in result.Content!.ConfigureAwait(false))
            {
                Expect(order?.Title, "Desk");
            }
        }
        catch (InvalidDataException ex)
        {
            ExpectContains(ex.Message, "16 bytes");
            return;
        }

        throw new InvalidOperationException("expected InvalidDataException, but the record was read");
    }

    private async Task CheckDefaultErrorResponseAsync()
    {
        using var typedResponse = CreateResponse(HttpStatusCode.BadGateway, "application/json", OrderJson);
        var typed = await messageFactory
            .FromResponse(typedResponse)
            .AddDefaultErrorResponse<Order>()
            .BuildResponseAsync(x => x, CancellationToken.None)
            .ConfigureAwait(false);

        Expect((typed.ContentObject as Order)?.Title, "Desk");

        // Without a type nothing is deserialized: the body - XML, say - stays text
        using var untypedResponse = CreateResponse(HttpStatusCode.BadGateway, "application/xml", "<order/>");
        var untyped = await messageFactory
            .FromResponse(untypedResponse)
            .AddDefaultErrorResponse()
            .BuildResponseAsync(x => x, CancellationToken.None)
            .ConfigureAwait(false);

        Expect(untyped.IsSuccess, expected: false);
        Expect(untyped.Content, "<order/>");
        Expect(untyped.ContentObject, expected: null);
    }

    private async Task CheckServerSentEventInfoAsync()
    {
        var events = new List<ServerSentEventInfo>();
        using var response = CreateResponse(
            HttpStatusCode.OK,
            "text/event-stream",
            $"retry: 1500\nid: 1\ndata: {OrderJson}\n\nevent: ping\nid: 2\ndata: ping\n\nevent: order\ndata: {OrderJson}\n\n");
        using var result = await messageFactory
            .FromResponse(response)
            .BuildStreamingEndpointResponseAsync<Order, OrderStreamResult>(
                x => new OrderStreamResult(x),
                StreamFraming.ServerSentEvents,
                new StreamReadOptions { ItemEventNames = ["order"], OnEvent = events.Add })
            .ConfigureAwait(false);

        var ids = new List<string?>();

        await foreach (var order in result.Content!.ConfigureAwait(false))
        {
            Expect(order?.Title, "Desk");
            ids.Add(result.LastEventId);
        }

        // The heartbeat is no item, but its id counts
        Expect(string.Join(",", ids), "1,2");
        Expect(events.Count, 2);
        Expect(events[0], new ServerSentEventInfo { LastEventId = "1", Retry = TimeSpan.FromMilliseconds(1500) });
        Expect(events[1], new ServerSentEventInfo { LastEventId = "2", EventName = "order", Retry = TimeSpan.FromMilliseconds(1500) });
    }

    private static async Task CheckServerSentEventReaderAsync()
    {
        // A client with JSON options of its own, as a generated one has - not the contract serializer of the library
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = SampleJsonContext.Default };
        var orderTypeInfo = (JsonTypeInfo<Order>)options.GetTypeInfo(typeof(Order));

        using var response = CreateResponse(
            HttpStatusCode.OK,
            "text/event-stream",
            $"id: 1\ndata: {OrderJson}\n\ndata: {OrderJson}\n\nid: 3\ndata: {OrderJson}\n\n");
        var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

        using var result = new OrderStreamResult(
            ServerSentEventReader.Read(response, stream, json => JsonSerializer.Deserialize(json, orderTypeInfo)));

        var ids = new List<string?>();

        await foreach (var order in result.Content!.ConfigureAwait(false))
        {
            Expect(order?.Title, "Desk");
            ids.Add(result.LastEventId);
        }

        // An event without an id leaves the last one as it was
        Expect(string.Join(",", ids), "1,1,3");
        Expect(result.LastEventId, "3");
        Expect(string.Join(",", result.Headers["X-Rate-Limit"]), "5");
    }

    private async Task CheckResponseHeaderCasingAsync()
    {
        using var response = CreateResponse(HttpStatusCode.OK, "application/json", OrderJson);

        var result = await messageFactory
            .FromResponse(response)
            .AddSuccessResponse<Order>(HttpStatusCode.OK)
            .BuildResponseAsync<Order>(CancellationToken.None)
            .ConfigureAwait(false);

        Expect(string.Join(",", result.Headers["X-RATE-LIMIT"]), "5");
        Expect(result.Headers.ContainsKey("content-type"), expected: true);
    }
}
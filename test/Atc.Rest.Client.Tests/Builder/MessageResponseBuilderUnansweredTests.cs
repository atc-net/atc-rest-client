namespace Atc.Rest.Client.Tests.Builder;

/// <summary>
/// A success that is not the answer to the request: a page where a followed redirect landed (a sign-in, a gateway's),
/// or the answer to the other method a redirect sent the request on as.
/// </summary>
public sealed class MessageResponseBuilderUnansweredTests
{
    private const string SignInPage = "<!DOCTYPE html><html><body><h1>Sign in to Contoso</h1></body></html>";
    private const string OrderJson = "{\"name\":\"Contoso order\"}";

    private readonly IContractSerializer serializer = new DefaultJsonContractSerializer();

    public static TheoryData<HttpStatusCode> SuccessStatusCodes
    {
        get
        {
            var data = new TheoryData<HttpStatusCode>();

            foreach (var statusCode in Enum.GetValues<HttpStatusCode>().Distinct().Where(x => (int)x is >= 200 and < 300))
            {
                data.Add(statusCode);
            }

            return data;
        }
    }

    /// <summary>
    /// The success statuses that carry a body: a 204 or 205 has none, so it is never a page
    /// </summary>
    public static TheoryData<HttpStatusCode> SuccessStatusCodesWithABody
    {
        get
        {
            var data = new TheoryData<HttpStatusCode>();

            foreach (var statusCode in Enum.GetValues<HttpStatusCode>().Distinct().Where(x => (int)x is >= 200 and < 300 && x is not (HttpStatusCode.NoContent or HttpStatusCode.ResetContent)))
            {
                data.Add(statusCode);
            }

            return data;
        }
    }

    public static TheoryData<string> PageMediaTypes
        => new("text/html", "text/html; charset=utf-8", "TEXT/HTML", "application/xhtml+xml");

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildResponseAsync_PageForAJsonModel_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(statusCode);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().Be(SignInPage);
        result.ContentObject.Should().Be(SignInPage);
    }

    [Theory]
    [MemberData(nameof(PageMediaTypes))]
    public async Task BuildResponseAsync_PageMediaType_IsNoSuccess(
        string mediaType)
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, mediaType);
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().Be(SignInPage);
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildResponseAsync_PageForAnUnregisteredSuccess_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange - the operation answers 204, the sign-in page comes with another status
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode == HttpStatusCode.NoContent ? HttpStatusCode.Accepted : HttpStatusCode.NoContent);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().Be(SignInPage);
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildResponseAsync_PageForASuccessWithoutContent_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageForATextResponse_IsTheAnswer()
    {
        // Arrange - a text answer of any text media type: a page is text too
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be(SignInPage);
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/xhtml+xml")]
    [InlineData("text/*")]
    [InlineData("*/*")]
    public async Task BuildResponseAsync_PageForATextResponseOfAPageMediaType_IsTheAnswer(
        string registeredMediaType)
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, registeredMediaType == "application/xhtml+xml" ? registeredMediaType : "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK, registeredMediaType);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageForATextResponseOfAnotherMediaType_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/plain");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_TextOfTheRegisteredMediaType_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "Contoso", "text/plain");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/plain");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be("Contoso");
    }

    [Fact]
    public async Task BuildResponseAsync_PageForAModelOfAPageMediaType_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "<p>Contoso</p>", "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK, "application/json");
        sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/html");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be("<p>Contoso</p>");
    }

    [Fact]
    public async Task BuildResponseAsync_JsonSentAsPlainText_IsTheAnswer()
    {
        // Arrange - a lax server, or a stub's new StringContent(json)
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "text/plain");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Fact]
    public async Task BuildResponseAsync_EmptyPage_IsNotJudged()
    {
        // Arrange - a server that labels every answer, an empty one too, text/html
        using var response = CreateResponse(HttpStatusCode.OK, string.Empty, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildResponseAsync_PageAnsweringAHead_IsNoSuccess()
    {
        // Arrange - a HEAD is followed to the sign-in as a HEAD: its answer has the page's headers, without the page
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Content.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildResponseAsync_PageAnsweringAHeadForAnyStatus_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateHeadResponse(statusCode, "text/html; charset=utf-8", contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(statusCode);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
    }

    [Fact]
    public async Task BuildResponseAsync_PageOfUnknownLengthAnsweringAHead_IsNoSuccess()
    {
        // Arrange
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: null);
        response.Content.Headers.ContentLength.Should().BeNull();
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
    }

    [Theory]
    [InlineData("text/html", "text/html")]
    [InlineData("text/*", "text/html")]
    [InlineData("*/*", "text/html")]
    [InlineData("application/xhtml+xml", "application/xhtml+xml")]
    public async Task BuildResponseAsync_PageAnsweringAHeadOfARegisteredPage_IsTheAnswer(
        string registeredMediaType,
        string pageMediaType)
    {
        // Arrange - a HEAD of an HTML download: the page is the operation's answer, and is registered
        using var response = CreateHeadResponse(HttpStatusCode.OK, pageMediaType, contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, registeredMediaType);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildResponseAsync_PageAnsweringAHeadForATextResponse_IsTheAnswer()
    {
        // Arrange
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildResponseAsync_PageOfLengthZeroAnsweringAHead_IsNoSuccess()
    {
        // Arrange - the length of a HEAD's answer tells nothing: a page that sends none reads as 0 once buffered
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: 0);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task BuildResponseAsync_PageOfLengthZeroAnsweringAHeadOfARegisteredPage_IsTheAnswer()
    {
        // Arrange
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: 0);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "text/html");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ResetContent)]
    [InlineData(HttpStatusCode.NotModified)]
    public async Task BuildResponseAsync_PageMediaTypeAnsweringAHeadWithoutABody_IsNotJudged(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateHeadResponse(statusCode, "text/html", contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildResponseAsync_JsonAnsweringAHead_IsTheAnswer()
    {
        // Arrange - the headers of the GET of the operation
        using var response = CreateHeadResponse(HttpStatusCode.OK, "application/json", contentLength: 64);
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_PageAnsweringAHead_IsNoSuccess()
    {
        // Arrange
        using var response = CreateHeadResponse(HttpStatusCode.OK, "text/html", contentLength: 4096);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BuildResponseAsync_HeadRedirectedToASignInPageWithoutALength_IsNoSuccess(
        bool buffered)
    {
        // Arrange - the sign-in page sends no length: once the empty answer is buffered, its length reads as 0
        await using var signIn = LoopbackServer.Start((response, _) => response.WriteHeadAsync(
            HttpStatusCode.OK,
            "text/html; charset=utf-8"));
        await using var redirect = LoopbackServer.Start((response, _) => response.WriteHeadAsync(
            HttpStatusCode.Found,
            contentType: null!,
            ("Location", new Uri(signIn.Uri, "sign-in").ToString()),
            ("Content-Length", "0")));
        using var http = new HttpClient { BaseAddress = redirect.Uri };
        using var request = new MessageRequestBuilder("/devices/2", serializer).Build(HttpMethod.Head);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        if (buffered)
        {
            await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        }

        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        response.RequestMessage!.Method.Should().Be(HttpMethod.Head);
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task BuildResponseAsync_HeadRedirectedToASignInPage_IsNoSuccess()
    {
        // Arrange - a real HttpClient follows the 302 for a HEAD as a HEAD, to a sign-in page that sends its headers
        await using var signIn = LoopbackServer.Start((response, _) => response.WriteHeadAsync(
            HttpStatusCode.OK,
            "text/html; charset=utf-8",
            ("Content-Length", SignInPage.Length.ToString(CultureInfo.InvariantCulture))));
        await using var redirect = LoopbackServer.Start((response, _) => response.WriteHeadAsync(
            HttpStatusCode.Found,
            contentType: null!,
            ("Location", new Uri(signIn.Uri, "sign-in").ToString()),
            ("Content-Length", "0")));
        using var http = new HttpClient { BaseAddress = redirect.Uri };
        using var request = new MessageRequestBuilder("/devices/2", serializer).Build(HttpMethod.Head);

        // Act
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        response.RequestMessage!.Method.Should().Be(HttpMethod.Head);
        response.Content.Headers.ContentLength.Should().Be(SignInPage.Length);
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task BuildResponseAsync_PageWithAnErrorStatus_IsTheErrorAsBefore()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Unauthorized, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);
        sut.AddErrorResponse<ProblemDetails>(HttpStatusCode.Unauthorized);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        result.Content.Should().Be(SignInPage);
        result.ContentObject.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageLongerThanTheErrorLimit_IsReadUpToTheLimit()
    {
        // Arrange
        var page = "<html><body>" + new string('x', 200) + "</body></html>";
        using var response = CreateResponse(HttpStatusCode.OK, page, "text/html");
        var sut = new MessageResponseBuilder(response, serializer, maxErrorContentLength: 16);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().StartWith("<html><body>xxxx");
        result.Content.Length.Should().BeLessThan(page.Length);
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodes))]
    public async Task BuildResponseAsync_PostSentOnAsGet_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange - the API's answer to a GET, where the operation is a POST
        using var response = CreateResponse(statusCode, OrderJson, "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(statusCode);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().Be(OrderJson);
        result.ContentObject.Should().Be(OrderJson);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task BuildResponseAsync_RequestSentOnAsGet_IsNoSuccess(
        string method)
    {
        // Arrange - after a 303 every method but GET and HEAD goes on as a GET
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json", SentOnAs(new HttpMethod(method), HttpMethod.Get));
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task BuildResponseAsync_RequestSentWithItsMethod_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Created, OrderJson, "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Post));
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.Created);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Fact]
    public async Task BuildResponseAsync_RequestNotBuiltByTheRequestBuilder_IsNotJudgedByItsMethod()
    {
        // Arrange - no method to compare with
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json");
        response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://orders.contoso.example/orders");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.SeeOther)]
    public async Task BuildResponseAsync_OperationThatAnswersWithARedirect_IsNotJudgedByItsMethod(
        HttpStatusCode redirect)
    {
        // Arrange - a post/redirect/get: the operation's own redirect is followed to its answer
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);
        sut.AddSuccessResponse(redirect);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildBinaryResponseAsync_Page_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().BeNull();
        result.ErrorContent.Should().Be(SignInPage);
        result.ErrorContentObject.Should().BeNull();
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_PostSentOnAsGet_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be(OrderJson);
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_PageForATextResponseOfAPageMediaType_IsTheAnswer()
    {
        // Arrange - a download of a page
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/html");

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        Encoding.UTF8.GetString(result.Content!).Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_SuccessStatusRegisteredAsAnError_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Accepted, OrderJson, "application/json");
        var sut = CreateSut(response);
        sut.AddErrorResponse<SuccessResponse>(HttpStatusCode.Accepted);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContentObject.Should().BeEquivalentTo(new SuccessResponse { Name = "Contoso order" });
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_OtherStatusRegisteredAsASuccess_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.NotModified, "cached", "application/octet-stream");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.NotModified);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        Encoding.UTF8.GetString(result.Content!).Should().Be("cached");
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildStreamBinaryResponseAsync_Page_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange - a download, where the redirect landed on a sign-in page
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().BeNull();
        result.ErrorContent.Should().Be(SignInPage);
        result.ErrorContentObject.Should().BeNull();
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_PostSentOnAsGet_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be(OrderJson);
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_File_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Content.Should().NotBeNull();
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_SuccessStatusRegisteredAsAnError_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Accepted, OrderJson, "application/json");
        var sut = CreateSut(response);
        sut.AddErrorResponse<SuccessResponse>(HttpStatusCode.Accepted);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContentObject.Should().BeEquivalentTo(new SuccessResponse { Name = "Contoso order" });
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_OtherStatusRegisteredAsASuccess_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.NotModified, "cached", "application/octet-stream");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.NotModified);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Content.Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodes))]
    public async Task BuildResponseAsync_PageForAFileOfAPageMediaType_IsTheAnswer(
        HttpStatusCode statusCode)
    {
        // Arrange - a download of a page
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode, "text/html");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.StatusCode.Should().Be(statusCode);
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes(SignInPage));
    }

    [Theory]
    [InlineData("text/html", "text/html")]
    [InlineData("text/*", "text/html")]
    [InlineData("*/*", "text/html")]
    [InlineData("application/xhtml+xml", "application/xhtml+xml")]
    [InlineData("*/*", "application/xhtml+xml")]
    public async Task BuildResponseAsync_PageForAFileOfARangeThatTakesIt_IsTheAnswer(
        string registeredMediaType,
        string pageMediaType)
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, pageMediaType);
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, registeredMediaType);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes(SignInPage));
    }

    [Fact]
    public async Task BuildResponseAsync_PageForAFileOfAnotherMediaType_IsNoSuccess()
    {
        // Arrange - a PDF download, where the redirect landed on a sign-in page
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "application/pdf");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_FileOfAnotherMediaTypeThanThePageRegistered_IsTheAnswer()
    {
        // Arrange - a download of a PDF or a page: the PDF is read by the status's own registration
        using var response = CreateResponse(HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);
        sut.AddSuccessResponse(HttpStatusCode.OK, "text/html");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes("%PDF-1.7"));
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodes))]
    public async Task BuildBinaryResponseAsync_PageForAFileOfAPageMediaType_IsTheAnswer(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode, "text/html");

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.StatusCode.Should().Be(statusCode);
        Encoding.UTF8.GetString(result.Content!).Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_FileOfAnyMediaType_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        Encoding.UTF8.GetString(result.Content!).Should().Be("%PDF-1.7");
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_PageForAFileOfAnotherMediaType_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "image/png");

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be(SignInPage);
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodes))]
    public async Task BuildStreamBinaryResponseAsync_PageForAFileOfAPageMediaType_IsTheAnswer(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode, "*/*");

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.StatusCode.Should().Be(statusCode);
        using var reader = new StreamReader(result.Content!);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_PageForAFileOfAnotherMediaType_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "application/octet-stream");

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be(SignInPage);
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildStreamingEndpointResponseAsync_Page_IsNoSuccess(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);

        // Act
        using var result = await sut.BuildStreamingEndpointResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(statusCode);
        result.Content.Should().BeNull();
        result.ErrorContent.Should().Be(SignInPage);
        result.ErrorContentObject.Should().BeNull();
    }

    [Fact]
    public async Task BuildStreamingEndpointResponseAsync_PostSentOnAsGet_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "[" + OrderJson + "]", "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);

        // Act
        using var result = await sut.BuildStreamingEndpointResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be("[" + OrderJson + "]");
    }

    [Fact]
    public async Task BuildStreamingEndpointResponseAsync_SuccessStatusRegisteredAsAnError_IsNoSuccess()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Accepted, OrderJson, "application/json");
        var sut = CreateSut(response);
        sut.AddErrorResponse<SuccessResponse>(HttpStatusCode.Accepted);

        // Act
        using var result = await sut.BuildStreamingEndpointResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContentObject.Should().BeEquivalentTo(new SuccessResponse { Name = "Contoso order" });
    }

    [Fact]
    public async Task BuildStreamingEndpointResponseAsync_OtherStatusRegisteredAsASuccess_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.NotModified, "[" + OrderJson + "]", "application/json");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.NotModified);

        // Act
        using var result = await sut.BuildStreamingEndpointResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);
        var items = new List<SuccessResponse?>();

        await foreach (var item in result.Content!)
        {
            items.Add(item);
        }

        // Assert
        result.IsSuccess.Should().BeTrue();
        items.Should().ContainSingle().Which!.Name.Should().Be("Contoso order");
    }

    [Theory]
    [MemberData(nameof(SuccessStatusCodesWithABody))]
    public async Task BuildStreamingResponseAsync_Page_Throws(
        HttpStatusCode statusCode)
    {
        // Arrange - the bare stream has no status to show: an empty one would hide the sign-in
        using var response = CreateResponse(statusCode, SignInPage, "text/html");
        var sut = CreateSut(response);

        // Act
        var act = () => ReadAllAsync(sut.BuildStreamingResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken));

        // Assert
        var exception = (await act.Should().ThrowAsync<RestClientDeserializationException>()).Which;
        exception.StatusCode.Should().Be(statusCode);
        exception.RawContent.Should().Be(SignInPage);
        exception.TargetType.Should().Be<SuccessResponse>();
        exception.Message.Should().Contain("text/html");
    }

    [Fact]
    public async Task BuildStreamingResponseAsync_PostSentOnAsGet_Throws()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "[" + OrderJson + "]", "application/json", SentOnAs(HttpMethod.Post, HttpMethod.Get));
        var sut = CreateSut(response);

        // Act
        var act = () => ReadAllAsync(sut.BuildStreamingResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken));

        // Assert
        var exception = (await act.Should().ThrowAsync<RestClientDeserializationException>()).Which;
        exception.StatusCode.Should().Be(HttpStatusCode.OK);
        exception.RawContent.Should().Be("[" + OrderJson + "]");
        exception.Message.Should().Contain("POST");
    }

    [Fact]
    public async Task BuildStreamingResponseAsync_Answer_HasItems()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "[" + OrderJson + "]", "application/json", SentOnAs(HttpMethod.Get, HttpMethod.Get));
        var sut = CreateSut(response);

        // Act
        var items = await ReadAllAsync(sut.BuildStreamingResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken));

        // Assert
        items.Should().ContainSingle().Which!.Name.Should().Be("Contoso order");
    }

    [Theory]
    [InlineData("PATCH")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task BuildResponseAsync_RequestSentOnAsAnotherMethodThanGet_IsTheAnswer(
        string method)
    {
        // Arrange - a handler that overrides the method on purpose (X-HTTP-Method-Override): a redirect only makes a GET
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json", SentOnAs(new HttpMethod(method), HttpMethod.Post));
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Fact]
    public async Task BuildBinaryResponseAsync_RequestSentOnAsPost_IsTheAnswer()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "%PDF-1.7", "application/pdf", SentOnAs(HttpMethod.Put, HttpMethod.Post));
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BuildResponseAsync_TwoRanges_TheMostSpecificIsUsed(
        bool anyFirst)
    {
        // Arrange - text/* is more specific than */*, whichever is registered first
        using var response = CreateResponse(HttpStatusCode.OK, "Contoso", "text/plain");
        var sut = CreateSut(response);

        if (anyFirst)
        {
            sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");
            sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/*");
        }
        else
        {
            sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/*");
            sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");
        }

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be("Contoso");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BuildResponseAsync_TwoRanges_TheOtherMediaTypeIsReadByTheWiderOne(
        bool anyFirst)
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var sut = CreateSut(response);

        if (anyFirst)
        {
            sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");
            sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/*");
        }
        else
        {
            sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/*");
            sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");
        }

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes("%PDF-1.7"));
    }

    [Theory]
    [InlineData("*/*")]
    [InlineData("text/*")]
    public async Task BuildResponseAsync_PageForAModelOfARange_IsNoSuccess(
        string range)
    {
        // Arrange - a model of a range takes no page: a page is no model
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK, range);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_JsonForAModelOfARange_IsTheModel()
    {
        // Arrange - springdoc's default content key
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Fact]
    public async Task BuildResponseAsync_PageForATextResponseAndAModelOfARange_IsTheText()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessTextResponse(HttpStatusCode.OK);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageForATextResponseAndAFileOfAnyMediaType_IsTheText()
    {
        // Arrange - the status's own text registration takes the page, so the range takes nothing of it
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");
        sut.AddSuccessTextResponse(HttpStatusCode.OK);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.ContentObject.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageForAModelOfATextRangeAndAFileOfAnyMediaType_IsTheFile()
    {
        // Arrange - the model of text/* takes no page, the file of */* does
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK, "text/*");
        sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes(SignInPage));
    }

    [Fact]
    public async Task BuildResponseAsync_JsonForAModelAndAFileOfAnyMediaType_IsTheModel()
    {
        // Arrange - the range takes what the status's own registration does not: a page
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "application/json");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);
        sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Fact]
    public async Task BuildResponseAsync_PageForAModelAndAFileOfAnyMediaType_IsTheFile()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);
        sut.AddSuccessResponse(HttpStatusCode.OK, "*/*");

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        FileBytes(result).Should().Equal(Encoding.UTF8.GetBytes(SignInPage));
    }

    [Fact]
    public async Task BuildResponseAsync_JsonSentAsPlainTextForAModelAndATextRange_IsTheModel()
    {
        // Arrange - the status's own registration comes before a range
        using var response = CreateResponse(HttpStatusCode.OK, OrderJson, "text/plain");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);
        sut.AddSuccessTextResponse(HttpStatusCode.OK, "text/*");

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessContent.Name.Should().Be("Contoso order");
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ResetContent)]
    [InlineData(HttpStatusCode.NotModified)]
    public async Task BuildResponseAsync_PageMediaTypeWithoutABodyOfUnknownLength_IsNotJudged(
        HttpStatusCode statusCode)
    {
        // Arrange - a server that labels every answer text/html, read as it arrives: no length yet
        using var response = CreateResponse(statusCode, string.Empty, "text/html");
        response.Content.Headers.ContentLength = null;
        response.Content.Headers.ContentLength.Should().BeNull();
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        var result = await sut.BuildResponseAsync(r => r, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ResetContent)]
    [InlineData(HttpStatusCode.NotModified)]
    public async Task BuildStreamBinaryResponseAsync_PageMediaTypeWithoutABodyOfUnknownLength_IsNotJudged(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var response = CreateResponse(statusCode, string.Empty, "text/html");
        response.Content.Headers.ContentLength = null;
        response.Content.Headers.ContentLength.Should().BeNull();
        var sut = CreateSut(response);
        sut.AddSuccessResponse(statusCode);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BuildStreamBinaryResponseAsync_PageOfUnknownLength_IsNoSuccess()
    {
        // Arrange - a sign-in page read as it arrives has no length yet, and is still a page
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        response.Content.Headers.ContentLength = null;
        response.Content.Headers.ContentLength.Should().BeNull();
        var sut = CreateSut(response);
        sut.AddSuccessResponse(HttpStatusCode.OK);

        // Act
        using var result = await sut.BuildStreamBinaryResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildResponseAsync_PageForATypedErrorResponse_HasNoErrorContent()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.OK, SignInPage, "text/html");
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.OK);
        sut.AddErrorResponse<ProblemDetails>(HttpStatusCode.BadRequest);

        // Act
        var result = await sut.BuildResponseAsync<SuccessResponse, ProblemDetails>(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorContent.Should().BeNull();
        result.Content.Should().Be(SignInPage);
    }

    [Fact]
    public async Task BuildStreamingResponseAsync_SuccessStatusRegisteredAsAnError_HasNoItems()
    {
        // Arrange
        using var response = CreateResponse(HttpStatusCode.Accepted, "[" + OrderJson + "]", "application/json");
        var sut = CreateSut(response);
        sut.AddErrorResponse(HttpStatusCode.Accepted);

        // Act
        var items = new List<SuccessResponse?>();

        await foreach (var item in sut.BuildStreamingResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken))
        {
            items.Add(item);
        }

        // Assert
        items.Should().BeEmpty();
    }

    [Fact]
    public async Task BuildResponseAsync_PostRedirectedWithA302_IsNoSuccess()
    {
        // Arrange - a real HttpClient follows the 302 and sends the POST on as a GET, to an address that answers it
        await using var orders = LoopbackServer.Start(async (response, _) =>
        {
            await response.WriteHeadAsync(HttpStatusCode.OK, "application/json");
            await response.WriteAsync(OrderJson);
        });
        await using var redirect = LoopbackServer.Start((response, _) => response.WriteHeadAsync(
            HttpStatusCode.Found,
            contentType: null!,
            ("Location", new Uri(orders.Uri, "orders").ToString()),
            ("Content-Length", "0")));
        using var http = new HttpClient { BaseAddress = redirect.Uri };
        using var request = new MessageRequestBuilder("/orders", serializer).Build(HttpMethod.Post);

        // Act
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        var sut = CreateSut(response);
        sut.AddSuccessResponse<SuccessResponse>(HttpStatusCode.Created);
        var result = await sut.BuildResponseAsync<SuccessResponse>(TestContext.Current.CancellationToken);

        // Assert
        response.RequestMessage!.Method.Should().Be(HttpMethod.Get);
        result.IsSuccess.Should().BeFalse();
        result.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private MessageResponseBuilder CreateSut(HttpResponseMessage response)
        => new(response, serializer);

    private static async Task<List<T?>> ReadAllAsync<T>(
        IAsyncEnumerable<T?> items)
    {
        var list = new List<T?>();

        await foreach (var item in items.WithCancellation(TestContext.Current.CancellationToken))
        {
            list.Add(item);
        }

        return list;
    }

    /// <summary>
    /// The bytes a downloaded file is read from: the body kept as bytes, or the text it was read as
    /// </summary>
    /// <param name="result">The response.</param>
    /// <returns>The bytes.</returns>
    private static byte[] FileBytes(EndpointResponse result)
        => result.ContentObject as byte[] ?? Encoding.UTF8.GetBytes(result.Content);

    /// <summary>
    /// The request as SocketsHttpHandler sends it on after a redirect: built with one method, sent with another
    /// </summary>
    private HttpRequestMessage SentOnAs(
        HttpMethod built,
        HttpMethod sent)
    {
        var request = new MessageRequestBuilder("/orders", serializer).Build(built);
        request.Method = sent;
        request.RequestUri = new Uri("https://orders.contoso.example/orders");
        return request;
    }

    /// <summary>
    /// The answer to a HEAD: the headers of a body, without the body
    /// </summary>
    private static HttpResponseMessage CreateHeadResponse(
        HttpStatusCode statusCode,
        string mediaType,
        long? contentLength)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Head, "https://login.contoso.example/sign-in"),
            Content = new ByteArrayContent([]),
        };

        response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        response.Content.Headers.ContentLength = contentLength;
        return response;
    }

    private static HttpResponseMessage CreateResponse(
        HttpStatusCode statusCode,
        string body,
        string mediaType,
        HttpRequestMessage? request = null)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            RequestMessage = request ?? new HttpRequestMessage(HttpMethod.Get, "https://login.contoso.example/sign-in"),
            Content = new StringContent(body, Encoding.UTF8),
        };

        response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        return response;
    }
}
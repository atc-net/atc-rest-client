namespace Atc.Rest.Client;

/// <summary>
/// Represents a response from an HTTP endpoint with typed success and error content.
/// </summary>
/// <typeparam name="TSuccess">The type of the success content.</typeparam>
/// <typeparam name="TError">The type of the error content.</typeparam>
public class EndpointResponse<TSuccess, TError>
    : EndpointResponse
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EndpointResponse{TSuccess, TError}"/> class by copying from another response.
    /// </summary>
    /// <param name="response">The response to copy from.</param>
    public EndpointResponse(EndpointResponse response)
        : base(response)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EndpointResponse{TSuccess, TError}"/> class.
    /// </summary>
    /// <param name="isSuccess">Whether the request was successful.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="content">The raw response content as a string.</param>
    /// <param name="contentObject">The deserialized content object.</param>
    /// <param name="headers">The response headers.</param>
    /// <remarks>
    /// The <paramref name="contentObject"/> is typed as <see cref="object"/> to allow passing <see langword="null"/>
    /// even when <typeparamref name="TSuccess"/> or <typeparamref name="TError"/> are value types (e.g., for failure responses).
    /// </remarks>
    public EndpointResponse(
        bool isSuccess,
        HttpStatusCode statusCode,
        string content,
        object? contentObject,
        IReadOnlyDictionary<string, IEnumerable<string>> headers)
        : base(isSuccess, statusCode, content, contentObject, headers)
    {
    }

    /// <summary>
    /// Gets the success content if the request was successful; otherwise, null.
    /// </summary>
    public TSuccess? SuccessContent => IsSuccess ? CastContent<TSuccess>() : default;

    /// <summary>
    /// Gets the error content if the request failed; otherwise, null.
    /// </summary>
    /// <remarks>
    /// Null as well when the error body is no <typeparamref name="TError"/> and is kept as its text: when it could not
    /// be deserialized, or the response is a success that is not the answer to the request (a page where a followed
    /// redirect landed). The text is in <see cref="EndpointResponse.Content"/>.
    /// </remarks>
    public TError? ErrorContent
        => IsSuccess || IsErrorText
            ? default
            : CastContent<TError>();

    /// <summary>
    /// The error body kept as its text, where it is no <typeparamref name="TError"/>
    /// </summary>
    private bool IsErrorText
        => ContentObject is string text &&
           ContentObject is not TError &&
           string.Equals(text, Content, StringComparison.Ordinal);
}
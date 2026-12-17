namespace Atc.Rest.Client.Builder;

/// <summary>
/// The method a request was built with, kept on the request. HttpClient sends a request on as another method when it
/// follows a redirect (a POST as a GET after a 301 or 302, any method but GET and HEAD after a 303) and changes the
/// method of the request itself, so the method it was built with is the one to compare the request's method with.
/// The method of a request the request builder did not build is null.
/// </summary>
internal static class RequestMethodStamp
{
    private const string Key = "Atc.Rest.Client.BuiltMethod";

#if NET
    private static readonly HttpRequestOptionsKey<HttpMethod> OptionsKey = new(Key);

    public static void Set(
        HttpRequestMessage request,
        HttpMethod method)
        => request.Options.Set(OptionsKey, method);

    public static HttpMethod? Get(HttpRequestMessage request)
        => request.Options.TryGetValue(OptionsKey, out var method)
            ? method
            : null;
#else
    public static void Set(
        HttpRequestMessage request,
        HttpMethod method)
        => request.Properties[Key] = method;

    public static HttpMethod? Get(HttpRequestMessage request)
        => request.Properties.TryGetValue(Key, out var method)
            ? method as HttpMethod
            : null;
#endif
}
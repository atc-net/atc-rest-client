namespace Atc.Rest.Client.Tests.TestTypes;

internal static class AsyncEnumeratorExtensions
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Moves to the next item, and fails instead of hanging the test run when none arrives.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="enumerator">The enumerator to move.</param>
    /// <returns>Whether there was a next item.</returns>
    public static Task<bool> NextAsync<T>(this IAsyncEnumerator<T> enumerator)
        => enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout);
}
using System.Runtime.CompilerServices;

namespace HappyCheats.Core.Updates;

internal static class FeedChecks
{
    // Each reader returns transport failures as data. Integrity failures abort
    // the remaining reads, and WhenAll observes every outstanding operation.
    internal static async IAsyncEnumerable<T> InOrderAsync<T>(string[] sources, bool concurrent,
        Func<string, CancellationToken, Task<T>> read, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!concurrent)
        {
            foreach (var source in sources)
                yield return await read(source, token).ConfigureAwait(false);
            yield break;
        }

        using var pending = CancellationTokenSource.CreateLinkedTokenSource(token);
        async Task<T> ProbeAsync(string source)
        {
            pending.Token.ThrowIfCancellationRequested();
            try { return await read(source, pending.Token).ConfigureAwait(false); }
            catch { pending.Cancel(); throw; }
        }

        // WhenAll preserves the input order regardless of network response time.
        var results = await Task.WhenAll(sources.Select(ProbeAsync)).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        foreach (var result in results) yield return result;
    }
}

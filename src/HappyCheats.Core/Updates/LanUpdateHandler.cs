using System.Net;
using System.Net.Sockets;

namespace HappyCheats.Core.Updates;

// Keep signed URLs, mirror order and receipts stable. Only the HTTP connection
// to a known mirror follows its current lease. Internet requests keep the OS proxy.
internal sealed class LanUpdateHandler : DelegatingHandler
{
    private readonly HttpMessageInvoker direct;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> lookup;
    private readonly TimeSpan lookupTimeout;

    internal LanUpdateHandler() : this(new HttpClientHandler(),
        new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false },
        (name, token) => Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, token),
        TimeSpan.FromMilliseconds(700)) { }

    internal LanUpdateHandler(HttpMessageHandler internet, HttpMessageHandler lan,
        Func<string, CancellationToken, Task<IPAddress[]>> lookup, TimeSpan lookupTimeout) : base(internet)
    {
        direct = new HttpMessageInvoker(lan);
        this.lookup = lookup;
        this.lookupTimeout = lookupTimeout;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var original = request.RequestUri!;
        if (request.Method != HttpMethod.Get || original.Scheme != Uri.UriSchemeHttp || original.Port != 17845
            || !original.AbsolutePath.StartsWith("/happycheats/", StringComparison.Ordinal)
            || original.Host is not ("192.168.2.76" or "192.168.2.59" or "192.168.2.51"))
            return await base.SendAsync(request, token).ConfigureAwait(false);

        token.ThrowIfCancellationRequested();
        var address = await ResolveAsync(original.Host, token).ConfigureAwait(false);
        if (address != null && address != original.Host)
        {
            try
            {
                request.RequestUri = new UriBuilder(original) { Host = address }.Uri;
                return await direct.SendAsync(request, token).ConfigureAwait(false);
            }
            catch (HttpRequestException) when (!token.IsCancellationRequested)
            {
                // The discovered host may have gone offline since resolution.
                // A response, including bad signed data, is never retried here.
            }
            finally { request.RequestUri = original; }
        }
        token.ThrowIfCancellationRequested();
        return await direct.SendAsync(request, token).ConfigureAwait(false);
    }

    private async Task<string?> ResolveAsync(string host, CancellationToken token)
    {
        // Only accept one home-subnet address, excluding other mirrors' reservations.
        string[] names = host switch
        {
            "192.168.2.76" => ["JACK-PC.local"],
            "192.168.2.59" => ["JackGPD.local", "GPD-PC.local"],
            "192.168.2.51" => ["JACK-NAS.local"],
            _ => []
        };
        foreach (var name in names)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(lookupTimeout);
            try
            {
                var results = await lookup(name, deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
                var candidates = results.Where(ip => ip.GetAddressBytes() is [192, 168, 2, var last]
                    && last is > 0 and < 255 && (last is not (76 or 59 or 51) || ip.ToString() == host)).Distinct().ToArray();
                if (candidates.Length > 0) return candidates.Length == 1 ? candidates[0].ToString() : null;
            }
            catch (SocketException) { }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        }
        return null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) direct.Dispose();
        base.Dispose(disposing);
    }
}

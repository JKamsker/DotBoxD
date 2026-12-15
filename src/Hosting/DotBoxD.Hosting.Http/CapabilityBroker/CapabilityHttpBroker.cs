using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Http;

internal sealed class CapabilityHttpBroker : IDisposable
{
    private readonly SafeInMemoryHttpMessageInvoker? _invoker;
    private readonly ICapabilityAuditSink? _defaultAudit;
    private readonly Dictionary<string, Queue<long>> _requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CapabilityUsage> _usage = new(StringComparer.Ordinal);
    private readonly object _limitsGate = new();

    public CapabilityHttpBroker(SafeInMemoryHttpMessageInvoker? invoker, ICapabilityAuditSink? defaultAudit)
    {
        _defaultAudit = defaultAudit;
        _invoker = invoker;
    }

    public async ValueTask<CapabilityHttpResponse> GetAsync(
        CapabilityBrokerContext context,
        Uri uri,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(uri);
        var started = DateTimeOffset.UtcNow;
        var correlationId = Guid.NewGuid();
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            context.Session.RevocationToken, context.Policy.RevocationToken);
        var operationToken = operationCancellation.Token;
        operationCancellation.CancelAfter(context.Limits.EffectiveOperationTimeout);
        var resource = uri.IsAbsoluteUri && string.IsNullOrEmpty(uri.UserInfo) ? uri.Authority : "[invalid]";
        var bytesWritten = 0L;
        var bytesRead = 0L;
        var allowed = false;
        var reason = "denied";
        var gateAcquired = false;
        try
        {
            EnsureHttps(uri);
            CapabilityHttpBrokerPolicy.EnsureCapability(context, resource);
            var requestBytes = SafeHttpRequestAccounting.MeasureGetRequestBytes(uri);
            if (requestBytes > context.Limits.MaxBytesWritten)
            {
                throw new CapabilityHttpException("HTTP request exceeds the configured byte limit.");
            }
            operationToken.ThrowIfCancellationRequested();
            Acquire(context.Session.Identity.Id, context.Limits);
            gateAcquired = true;
            var addresses = await CapabilityHttpBrokerPolicy.ResolveAddressesAsync(uri, context, operationToken).ConfigureAwait(false);
            CapabilityHttpBrokerPolicy.EnsureCapability(context, resource);
            bytesWritten = requestBytes;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var pinnedResponse = await SafePinnedHttpTransport.SendAsync(_invoker, request, addresses, operationToken).ConfigureAwait(false);
            var response = pinnedResponse.Message;
            CapabilityHttpBrokerPolicy.EnsureSuccessfulResponse(response, uri);

            bytesRead = SafeHttpResponseAccounting.MeasureMetadataBytes(response);
            var body = await ReadBoundedAsync(response.Content, context.Limits.MaxBytesRead - bytesRead, operationToken).ConfigureAwait(false);
            bytesRead += body.Length;
            allowed = true;
            reason = "granted";
            return new CapabilityHttpResponse((int)response.StatusCode, new Dictionary<string, string>(), body);
        }
        catch (Exception ex) when (ex is OperationCanceledException or CapabilityHttpException)
        {
            reason = ex is OperationCanceledException ? "cancelled or timed out" : ex.Message;
            throw;
        }
        finally
        {
            if (gateAcquired)
            {
                Release(context.Session.Identity.Id, bytesRead, bytesWritten);
            }
            Record(context, correlationId, started, resource, allowed, reason, bytesRead, bytesWritten);
        }
    }

    public void Dispose()
    {
        lock (_limitsGate)
        {
            _requests.Clear();
            _usage.Clear();
        }
    }

    public CapabilityUsage GetUsage(PluginIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_limitsGate)
        {
            return _usage.TryGetValue(identity.Id, out var usage) ? usage : new CapabilityUsage();
        }
    }

    private void Record(CapabilityBrokerContext context, Guid correlationId, DateTimeOffset started,
        string resource, bool allowed, string reason, long bytesRead, long bytesWritten)
        => (context.Audit ?? _defaultAudit ?? NullCapabilityAuditSink.Instance).Record(new CapabilityAuditEvent(
            started, correlationId, context.Session.Identity, context.Session.PolicyVersion,
            CapabilityHttpBrokerPolicy.CapabilityId, resource.Length <= 255 ? resource : "[invalid]", allowed, reason, bytesRead, bytesWritten, Duration: DateTimeOffset.UtcNow - started));

    private void Release(string pluginId, long read, long written)
    {
        lock (_limitsGate)
        {
            var current = GetCurrent(pluginId);
            _usage[pluginId] = current with
            {
                ActiveOperations = Math.Max(0, current.ActiveOperations - 1),
                BytesRead = checked(current.BytesRead + read),
                BytesWritten = checked(current.BytesWritten + written)
            };
        }
    }

    private CapabilityUsage GetCurrent(string id) => _usage.TryGetValue(id, out var current) ? current : new();

    private void Acquire(string pluginId, CapabilityResourceLimits limits)
    {
        lock (_limitsGate)
        {
            var current = GetCurrent(pluginId);
            if (!_requests.TryGetValue(pluginId, out var requests))
            {
                requests = new Queue<long>();
                _requests.Add(pluginId, requests);
            }

            var now = Environment.TickCount64;
            while (requests.TryPeek(out var oldest) && now - oldest >= 60_000)
            {
                requests.Dequeue();
            }

            if (current.ActiveOperations >= limits.MaxConcurrentOperations || requests.Count >= limits.MaxHttpRequestsPerMinute)
            {
                throw new CapabilityHttpException("HTTP request or concurrency limit exceeded.");
            }

            requests.Enqueue(now);
            _usage[pluginId] = current with { ActiveOperations = current.ActiveOperations + 1 };
        }
    }

    private static async ValueTask<byte[]> ReadBoundedAsync(HttpContent content, long maxBytes, CancellationToken cancellationToken)
    {
        if (maxBytes < 0 || content.Headers.ContentLength > maxBytes)
        {
            throw new CapabilityHttpException("HTTP response exceeds the configured byte limit.");
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return output.ToArray();
                }

                if (output.Length + read > maxBytes)
                {
                    throw new CapabilityHttpException("HTTP response exceeds the configured byte limit.");
                }

                output.Write(buffer, 0, read);
            }
        }
    }

    private static void EnsureHttps(Uri uri)
    {
        if (!uri.IsAbsoluteUri || string.IsNullOrEmpty(uri.Host) || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new CapabilityHttpException("Only HTTPS URIs without user information are allowed.");
        }
    }

}

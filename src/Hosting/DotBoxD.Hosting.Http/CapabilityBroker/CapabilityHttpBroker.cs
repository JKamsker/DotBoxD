using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;

namespace DotBoxD.Hosting.Http;

internal sealed class CapabilityHttpBroker : IDisposable
{
    private readonly SafeInMemoryHttpMessageInvoker? _invoker;
    private readonly ICapabilityAuditSink? _defaultAudit;
    private readonly CapabilityOperationAdmission _admission;
    private readonly Dictionary<string, Queue<long>> _requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CapabilityUsage> _usage = new(StringComparer.Ordinal);
    private readonly object _limitsGate = new();

    public CapabilityHttpBroker(
        SafeInMemoryHttpMessageInvoker? invoker, ICapabilityAuditSink? defaultAudit, CapabilityOperationAdmission admission)
    {
        _defaultAudit = defaultAudit;
        _invoker = invoker;
        _admission = admission;
    }

    public async ValueTask<CapabilityHttpResponse> GetAsync(
        CapabilityBrokerContext context,
        Uri uri,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(uri);
        var started = DateTimeOffset.UtcNow;
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            context.Session.RevocationToken, context.Policy.RevocationToken);
        using var grantExpiryCancellation = new CancellationTokenSource();
        using var operationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(
            operationCancellation.Token, grantExpiryCancellation.Token);
        var operationToken = operationTokenSource.Token;
        operationCancellation.CancelAfter(context.Limits.EffectiveOperationTimeout);
        var resource = uri.IsAbsoluteUri && string.IsNullOrEmpty(uri.UserInfo) ? SafeHttpUriAudit.AuditAuthority(uri) : "[invalid]";
        var bytesWritten = 0L;
        var bytesRead = 0L;
        var reason = CapabilityOperationOutcome.Denied;
        var admitted = false;
        try
        {
            EnsureHttps(uri);
            CapabilityHttpBrokerPolicy.EnsureCapability(context, uri);
            var requestBytes = SafeHttpRequestAccounting.MeasureGetRequestBytes(uri);
            if (requestBytes > context.Limits.MaxBytesWritten)
            {
                throw new CapabilityHttpException("HTTP request exceeds the configured byte limit.");
            }
            operationToken.ThrowIfCancellationRequested();
            Admit(context.Session.Identity.Id, context.Limits);
            admitted = true;
            var addresses = await CapabilityHttpBrokerPolicy.ResolveAddressesAsync(uri, context, operationToken).ConfigureAwait(false);
            // Expiry and revocation are checked again after admission and DNS, immediately before sending.
            if (!CapabilityHttpBrokerPolicy.IsRequestGranted(context, uri, addresses, out var expiresAt))
            {
                throw CapabilityHttpBrokerPolicy.NotGranted();
            }

            CapabilityHttpBrokerPolicy.ScheduleExpiry(expiresAt, grantExpiryCancellation);
            bytesWritten = requestBytes;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var pinnedResponse = await SafePinnedHttpTransport.SendAsync(_invoker, request, addresses, operationToken).ConfigureAwait(false);
            var response = pinnedResponse.Message;
            CapabilityHttpBrokerPolicy.ThrowIfEnded(context, uri, addresses, grantExpiryCancellation);
            CapabilityHttpBrokerPolicy.EnsureSuccessfulResponse(response, uri);

            bytesRead = SafeHttpResponseAccounting.MeasureMetadataBytes(response);
            var body = await ReadBoundedAsync(response.Content, context.Limits.MaxBytesRead - bytesRead, operationToken).ConfigureAwait(false);
            bytesRead += body.Length;
            CapabilityHttpBrokerPolicy.ThrowIfEnded(context, uri, addresses, grantExpiryCancellation);
            reason = CapabilityOperationOutcome.Granted;
            return new CapabilityHttpResponse((int)response.StatusCode, new Dictionary<string, string>(), body);
        }
        catch (Exception ex)
        {
            reason = CapabilityOperationOutcome.Classify(
                ex, context, cancellationToken, static exception => (exception as CapabilityHttpException)?.Message,
                grantExpiryCancellation.Token);
            throw;
        }
        finally
        {
            if (admitted)
            {
                Release(context.Session.Identity.Id, bytesRead, bytesWritten);
            }

            CapabilityOperationOutcome.Record(context.Audit ?? _defaultAudit ?? NullCapabilityAuditSink.Instance,
                new CapabilityAuditEvent(started, Guid.NewGuid(), context.Session.Identity, context.Session.PolicyVersion,
                    CapabilityHttpBrokerPolicy.CapabilityId, resource.Length <= 255 ? resource : "[invalid]",
                    string.Equals(reason, CapabilityOperationOutcome.Granted, StringComparison.Ordinal), reason,
                    bytesRead, bytesWritten, Duration: DateTimeOffset.UtcNow - started));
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
            var usage = _usage.TryGetValue(identity.Id, out var current) ? current : new CapabilityUsage();
            return usage with { ActiveOperations = _admission.GetActiveOperations(identity.Id) };
        }
    }

    private void Release(string pluginId, long read, long written)
    {
        _admission.Exit(pluginId);
        lock (_limitsGate)
        {
            var current = _usage.TryGetValue(pluginId, out var usage) ? usage : new CapabilityUsage();
            _usage[pluginId] = current with
            {
                BytesRead = checked(current.BytesRead + read),
                BytesWritten = checked(current.BytesWritten + written)
            };
        }
    }

    private void Admit(string pluginId, CapabilityResourceLimits limits)
    {
        lock (_limitsGate)
        {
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

            // The rolling request budget is per HTTP broker; concurrency is shared with storage.
            if (requests.Count >= limits.MaxHttpRequestsPerMinute ||
                !_admission.TryEnter(pluginId, limits.MaxConcurrentOperations))
            {
                throw new CapabilityHttpException("HTTP request or concurrency limit exceeded.");
            }

            requests.Enqueue(now);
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

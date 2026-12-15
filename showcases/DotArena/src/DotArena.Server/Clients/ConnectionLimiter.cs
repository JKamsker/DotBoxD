namespace DotArena.Server.Clients;

/// <summary>
/// Caps long-lived browser connections (player WebSockets and Blazor circuits) in total and per client address.
/// Each one holds server memory for as long as it is open, and anyone can open them, so without a cap a client
/// could make the server hold an unbounded number. Requests over the cap get 429.
/// </summary>
public sealed class ConnectionLimiter(int maxTotal, int maxPerAddress)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _perAddress = new(StringComparer.Ordinal);
    private int _total;

    public int Open
    {
        get
        {
            lock (_gate)
            {
                return _total;
            }
        }
    }

    public bool TryEnter(string address)
    {
        lock (_gate)
        {
            var fromAddress = _perAddress.GetValueOrDefault(address);
            if (_total >= maxTotal || fromAddress >= maxPerAddress)
            {
                return false;
            }

            _perAddress[address] = fromAddress + 1;
            _total++;
            return true;
        }
    }

    public void Exit(string address)
    {
        lock (_gate)
        {
            _total--;
            var left = _perAddress.GetValueOrDefault(address) - 1;
            if (left > 0)
            {
                _perAddress[address] = left;
            }
            else
            {
                _perAddress.Remove(address);
            }
        }
    }

    /// <summary>Applies the limiter to the long-lived endpoints: <c>/ws</c> and Blazor's <c>/_blazor</c> hub.</summary>
    public void Use(IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/ws") && !context.Request.Path.StartsWithSegments("/_blazor"))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var address = context.Connection.RemoteIpAddress?.ToString() ?? "";
            if (!TryEnter(address))
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }

            try
            {
                await next(context).ConfigureAwait(false);
            }
            finally
            {
                Exit(address);
            }
        });
}

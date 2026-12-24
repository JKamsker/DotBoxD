namespace DotArena.Plugins.Bots.Sensing;

/// <summary>Lets at most <paramref name="atOnce"/> calls run at the same time; the others wait for a free place.</summary>
public sealed class CallLimit(int atOnce)
{
    private readonly SemaphoreSlim _places = new(atOnce);

    public async Task<T> RunAsync<T>(Func<ValueTask<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        await _places.WaitAsync();
        try
        {
            return await call();
        }
        finally
        {
            _places.Release();
        }
    }
}

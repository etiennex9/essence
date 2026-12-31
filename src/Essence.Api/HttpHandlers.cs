namespace Essence.Api;

/// <summary>
/// The handlers of every HTTP client of the API (routing, the address search, their status servers, GitHub): one per
/// client, kept as long as the API runs, whose connections are replaced instead. The factory's own way, a new handler every
/// 2 minutes, is there for the same thing (finding a container that came back at another address), and on .NET 11 each one
/// leaves two metrics behind that are never released: several MB a day here, with two statuses asked every 5 seconds, and
/// a <c>/metrics</c> that takes longer as they add up (https://github.com/dotnet/runtime/issues/136418).
/// </summary>
public static class HttpHandlers
{
    /// <summary>A connection is replaced after this long, which looks its server's address up again.</summary>
    public static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// For every client, those added later too, before its own settings: a client that needs more sets it with
    /// <c>UseSocketsHttpHandler</c>, which keeps these, not <c>ConfigurePrimaryHttpMessageHandler</c>, which starts from
    /// another handler. No cookies: a handler kept this long would keep them as long, and none of the servers needs any.
    /// </summary>
    public static IServiceCollection AddLastingHttpHandlers(this IServiceCollection services) =>
        services.ConfigureHttpClientDefaults(client => client
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .UseSocketsHttpHandler((handler, _) =>
            {
                handler.PooledConnectionLifetime = ConnectionLifetime;
                handler.UseCookies = false;
            }));
}

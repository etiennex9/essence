using Essence.Ranking;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Essence.Api.Tests;

/// <summary>
/// The API's HTTP clients keep their handler and renew its connections (<see cref="HttpHandlers"/>): a handler made again
/// every 2 minutes, the factory's default, is never fully released on .NET 11, and the API's memory grew with its uptime.
/// </summary>
public sealed class HttpHandlersTests
{
    /// <summary>Every client the API registers, as the factory names them, and its own timeout to connect.</summary>
    public static TheoryData<string, TimeSpan> Clients { get; } = new()
    {
        { nameof(OsrmClient), TimeSpan.FromSeconds(1) },
        { nameof(PhotonClient), TimeSpan.FromSeconds(1) },
        { DataServiceMonitor.ClientName(DataService.Routing), Timeout.InfiniteTimeSpan },
        { DataServiceMonitor.ClientName(DataService.Geocoding), Timeout.InfiniteTimeSpan },
        { AndroidReleaseWatcher.ClientName, Timeout.InfiniteTimeSpan },
    };

    [Theory]
    [MemberData(nameof(Clients))]
    public void Each_client_keeps_its_handler_and_renews_its_connections_without_cookies(string name, TimeSpan connectTimeout)
    {
        using var factory = Factory();
        var services = factory.Services;

        var options = services.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(name);
        // A client that isn't registered would get the defaults and pass for one that is.
        Assert.NotEmpty(options.HttpClientActions);
        Assert.Equal(Timeout.InfiniteTimeSpan, options.HandlerLifetime);
        var handler = PrimaryHandler(services, name);
        Assert.Equal(HttpHandlers.ConnectionLifetime, handler.PooledConnectionLifetime);
        Assert.False(handler.UseCookies);
        Assert.Equal(connectTimeout, handler.ConnectTimeout);
    }

    [Fact]
    public void A_client_added_later_does_too()
    {
        using var factory = Factory();

        var options = factory.Services.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get("added later");

        Assert.Equal(Timeout.InfiniteTimeSpan, options.HandlerLifetime);
        Assert.Equal(HttpHandlers.ConnectionLifetime, PrimaryHandler(factory.Services, "added later").PooledConnectionLifetime);
    }

    /// <summary>The handler that connects, under the factory's own (its lifetime, logs, the resilience pipeline).</summary>
    private static SocketsHttpHandler PrimaryHandler(IServiceProvider services, string name)
    {
        var handler = services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        return Assert.IsType<SocketsHttpHandler>(handler);
    }

    /// <summary>The API as it's set up, following the Android app's releases, without its background work: nothing is asked.</summary>
    private static WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Essence", "Host=localhost;Database=unused");
            builder.UseSetting("AndroidUpdates:Repository", "owner/essence");
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        });
}

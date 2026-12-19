using System.Linq;
using Editor.Demo.Host;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Editor.E2ETests;

/// <summary>One demo host for the assembly, on a free loopback port.</summary>
public sealed class DemoHostFixture : IAsyncLifetime
{
    private WebApplication _app = null!;

    public string BaseUrl { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _app = DemoHost.Create("http://127.0.0.1:0", quiet: true);
        await _app.StartAsync();
        BaseUrl = _app.Urls.First();
    }

    public async Task DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

[CollectionDefinition(nameof(DemoHostCollection))]
public sealed class DemoHostCollection : ICollectionFixture<DemoHostFixture> { }

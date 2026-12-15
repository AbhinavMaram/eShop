using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using eShop.EventBus.Events;
using eShop.IntegrationEventLogEF;
using eShop.IntegrationEventLogEF.Services;
using eShop.Ordering.API.Infrastructure.Services;
using eShop.Tests.Shared;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;

namespace eShop.Ordering.FunctionalTests;

public sealed class OrderingApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly IHost _app;

    public IResourceBuilder<PostgresServerResource> Postgres { get; private set; }
    public IResourceBuilder<PostgresServerResource> IdentityDB { get; private set; }
    public IResourceBuilder<DotnetProjectResource> IdentityApi { get; private set; }

    private string _postgresConnectionString;

    public OrderingApiFixture()
    {
        var options = new DistributedApplicationOptions { AssemblyName = typeof(OrderingApiFixture).Assembly.FullName, DisableDashboard = true };
        var appBuilder = DistributedApplication.CreateBuilder(options);
        Postgres = appBuilder.AddPostgres("OrderingDB");
        IdentityDB = appBuilder.AddPostgres("IdentityDB");
        IdentityApi = appBuilder.AddDotnetProject("identity-api", RepositoryPaths.ProjectPath("Identity.API", "Identity.API.csproj")).WithReference(IdentityDB);
        _app = appBuilder.Build();
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(config =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string>
            {
                { $"ConnectionStrings:{Postgres.Resource.Name}", _postgresConnectionString },
                { "Identity:Url", IdentityApi.GetEndpoint("http").Url }
            });
        });
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStartupFilter>(new AutoAuthorizeStartupFilter());
            services.AddSingleton<IIntegrationEventLogService, NoOpIntegrationEventLogService>();
            services.AddSingleton<ICatalogService, StubCatalogService>();
        });
        return base.CreateHost(builder);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _app.StopAsync();
        if (_app is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync().ConfigureAwait(false);
        }
        else
        {
            _app.Dispose();
        }
    }

    public async ValueTask InitializeAsync()
    {
        await _app.StartAsync();
        _postgresConnectionString = await Postgres.Resource.GetConnectionStringAsync();
    }

    // The real service finds event types in the entry assembly, which is this test project rather than Ordering.API.
    private class NoOpIntegrationEventLogService : IIntegrationEventLogService
    {
        public Task<IEnumerable<IntegrationEventLogEntry>> RetrieveEventLogsPendingToPublishAsync(Guid transactionId)
            => Task.FromResult(Enumerable.Empty<IntegrationEventLogEntry>());
        public Task SaveEventAsync(IntegrationEvent @event, IDbContextTransaction transaction) => Task.CompletedTask;
        public Task MarkEventAsPublishedAsync(Guid eventId) => Task.CompletedTask;
        public Task MarkEventAsInProgressAsync(Guid eventId) => Task.CompletedTask;
        public Task MarkEventAsFailedAsync(Guid eventId) => Task.CompletedTask;
    }

    /// <summary>A catalog in which only product 12 exists.</summary>
    private class StubCatalogService : ICatalogService
    {
        public Task<IReadOnlyList<CatalogProduct>> GetProductsAsync(IEnumerable<int> ids)
            => Task.FromResult<IReadOnlyList<CatalogProduct>>(
                ids.Where(id => id == 12).Select(id => new CatalogProduct(id, $"Catalog product {id}", 25.50m)).ToList());
    }

    private class AutoAuthorizeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return builder =>
            {
                builder.UseMiddleware<AutoAuthorizeMiddleware>();
                next(builder);
            };
        }
    }
}

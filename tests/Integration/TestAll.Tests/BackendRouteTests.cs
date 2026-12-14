using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RepoStack;
using RepoStack.SqlServer;
using TestAll.Web.Data;
using TestAll.Web.Models;
using TestAll.Web.Testing;

namespace TestAll.Tests;

public sealed class BackendRouteTests
{
    [Fact]
    public async Task BackendSpecificEndpointsAreOnlyMappedForTheirBackend()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddScoped<BackendResolver>(_ => null!);
        builder.Services.AddScoped<RepositoryContractExercise>(_ => null!);
        builder.Services.AddScoped<LinqExercise>(_ => null!);
        builder.Services.AddScoped<IProvider<Book>>(_ => null!);
        builder.Services.AddScoped<IRepository<Book>>(_ => null!);
        builder.Services.AddScoped<ITransactionManager>(_ => null!);
        builder.Services.AddKeyedScoped<NpgsqlDataSource>(
            "postgresql-data-source",
            (_, _) => null!);
        builder.Services.AddKeyedScoped<SqlServerSession>(
            BackendKeys.SqlServer,
            (_, _) => null!);
        await using var app = builder.Build();
        BackendEndpoints.MapBackend(
            app,
            "MongoDB",
            "MongoDB",
            BackendKeys.MongoDB);

        var endpointRoutes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText);

        Assert.DoesNotContain(endpointRoutes, route => route is not null &&
            (route.EndsWith("/ef-di", StringComparison.Ordinal) ||
             route.EndsWith("/ef-regressions", StringComparison.Ordinal) ||
             route.EndsWith("/ef-rollback", StringComparison.Ordinal) ||
             route.EndsWith("/ef-delete-database-matches", StringComparison.Ordinal) ||
             route.Contains("/postgresql-", StringComparison.Ordinal) ||
             route.Contains("/sqlserver-", StringComparison.Ordinal) ||
             route.EndsWith("/constructed-contains", StringComparison.Ordinal) ||
             route.EndsWith("/widened-arithmetic", StringComparison.Ordinal) ||
             route.EndsWith("/sql-bitwise-projection", StringComparison.Ordinal) ||
             route.EndsWith("/sql-decimal-to-int", StringComparison.Ordinal) ||
             route.EndsWith("/sql-negated-lifted-comparison", StringComparison.Ordinal) ||
             route.EndsWith("/large-sql-contains", StringComparison.Ordinal)));
    }
}

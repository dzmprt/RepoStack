var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithLifetime(ContainerLifetime.Session)
    .WithPgAdmin();

var prefix = $"repostack_test_{Guid.NewGuid():N}_";
var library = postgres.AddDatabase("library", prefix + "ef");
var postgresLibrary = postgres.AddDatabase("library-postgres", prefix + "pg");
var mongodb = builder.AddMongoDB("mongodb")
    .WithReplicaSet()
    .AddDatabase("library-mongodb", prefix + "mongo");
var sqlServer = builder.AddSqlServer("sqlserver").AddDatabase("library-sqlserver", prefix + "sql");

var web = builder.AddDotnetProject(
        "web",
        "../TestAll.Web/TestAll.Web.csproj")
    .WithReference(library)
    .WithReference(postgresLibrary)
    .WithReference(mongodb)
    .WithReference(sqlServer)
    .WithEnvironment("TestAll__AllowDestructiveReset", "true")
    .WithEnvironment("TestAll__DatabasePrefix", prefix)
    .WaitFor(library)
    .WaitFor(postgresLibrary)
    .WaitFor(mongodb)
    .WaitFor(sqlServer)
    .WithHttpEndpoint(name: "http")
    .WithHttpHealthCheck("/health");

var benchmark = Environment.GetEnvironmentVariable("REPOSTACK_BENCHMARK") == "1";
var runner = benchmark
    ? builder.AddExecutable("benchmarks", "dotnet", "../TestAll.Benchmarks",
        "run", "--no-build", "-c", "Release")
        .WithEnvironment("REPOSTACK_BENCHMARK", "1")
    : builder.AddExecutable(
        "integration-tests",
        "dotnet",
        "../TestAll.Tests",
        "test",
        "--no-restore",
        "--nologo",
        "--logger", "trx;LogFileName=integration.trx");
runner
    .WithReference(web)
    .WithReference(library)
    .WithReference(postgresLibrary)
    .WithReference(mongodb)
    .WithReference(sqlServer)
    .WaitFor(web);

await using var app = builder.Build();
if (!benchmark && Environment.GetEnvironmentVariable("REPOSTACK_TEST_ONCE") != "1")
{
    await app.RunAsync();
    return;
}

using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
await app.StartAsync(timeout.Token);
try
{
    var exitCode = 1;
    await app.ResourceNotifications.WaitForResourceAsync(runner.Resource.Name, resource =>
    {
        if (resource.Snapshot.ExitCode is not int code)
            return false;
        exitCode = code;
        return true;
    }, timeout.Token);
    Environment.ExitCode = exitCode;
}
finally
{
    await app.StopAsync();
}

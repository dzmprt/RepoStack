var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithLifetime(ContainerLifetime.Session)
    .WithPgAdmin();

var library = postgres.AddDatabase("library");
var postgresLibrary = postgres.AddDatabase("library-postgres");
var mongodb = builder.AddMongoDB("mongodb")
    .WithReplicaSet()
    .AddDatabase("library-mongodb");
var sqlServer = builder.AddSqlServer("sqlserver").AddDatabase("library-sqlserver");

var web = builder.AddDotnetProject(
        "web",
        "../TestAll.Web/TestAll.Web.csproj")
    .WithReference(library)
    .WithReference(postgresLibrary)
    .WithReference(mongodb)
    .WithReference(sqlServer)
    .WithEnvironment("TestAll__AllowDestructiveReset", "true")
    .WaitFor(library)
    .WaitFor(postgresLibrary)
    .WaitFor(mongodb)
    .WaitFor(sqlServer)
    .WithHttpEndpoint(name: "http")
    .WithHttpHealthCheck("/health");

builder.AddExecutable(
        "integration-tests",
        "dotnet",
        "../TestAll.Tests",
        "test",
        "--no-restore",
        "--nologo")
    .WithReference(web)
    .WithReference(library)
    .WithReference(postgresLibrary)
    .WithReference(mongodb)
    .WithReference(sqlServer)
    .WaitFor(web);

builder.Build().Run();

using Microsoft.EntityFrameworkCore;
using RepoStack.EntityFrameworkCore;
using TestAll.Web.Data;
using TestAll.Web.Models;
using TestAll.Web.Testing;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<LibraryDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("library")));
builder.Services.AddRepoStackEntityFrameworkCore<LibraryDbContext>();
builder.Services.AddTestAllBackends(builder.Configuration);
builder.Services.AddScoped<RepositoryContractExercise>();
builder.Services.AddScoped<LinqExercise>();
builder.Services.AddScoped<BackendResolver>();
builder.Services.AddHostedService<BackendDatabaseInitializer>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.MapHealthChecks("/health");

BackendEndpoints.MapBackend(
    app, "EntityFrameworkCore", "EntityFrameworkCore", BackendKeys.EntityFrameworkCore);
BackendEndpoints.MapBackend(app, "MongoDB", "MongoDB", BackendKeys.MongoDB);
BackendEndpoints.MapBackend(app, "PostgreSQL", "PostgreSQL", BackendKeys.PostgreSQL);
BackendEndpoints.MapBackend(app, "SqlServer", "SqlServer", BackendKeys.SqlServer);

app.Run();

public partial class Program;

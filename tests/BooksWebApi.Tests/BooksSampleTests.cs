using System.Data;
using System.Net;
using System.Text.Json;
using Books.Application;
using Books.Application.UseCase.Authors.Commands.CreateAuthor;
using Books.Application.UseCase.Books.Commands.CreateBook;
using Books.Application.UseCase.Genres.Commands.CreateGenre;
using Books.Domain;
using Books.Infrastructure;
using Books.WebApi;
using Books.WebApi.Middlewares;
using Books.WebApi.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MitMediator;
using System.Net.Http.Json;

namespace BooksWebApi.Tests;

public sealed class BooksSampleTests
{
    [Fact]
    public async Task BooksSampleServiceProviderOwnsItsSqliteKeeper()
    {
        var services = new ServiceCollection().AddPersistenceServices().BuildServiceProvider();
        await using var keeper = services.GetRequiredService<SqliteConnection>();
        await services.DisposeAsync();

        Assert.Equal(ConnectionState.Closed, keeper.State);
    }

    [Fact]
    public async Task BooksSampleAppInstancesSeedAndServeSeparateDatabases()
    {
        var firstBuilder = WebApplication.CreateSlimBuilder();
        firstBuilder.Services.AddApplicationServices().AddPersistenceServices();
        await using var first = firstBuilder.Build();
        first.InitDatabase();
        first.UseGenresApi();
        first.Urls.Add("http://127.0.0.1:0");
        await first.StartAsync();
        using var firstClient = new HttpClient { BaseAddress = new Uri(first.Urls.Single()) };
        var (status, _) = await CreatedResourceExercise.ReadCreatedResourceAsync(
            firstClient, "api/v1/genres", new { GenreName = "App One Only" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, status);

        var genres = await firstClient.GetFromJsonAsync<GenreResponse[]>("api/v1/genres");
        Assert.NotNull(genres);
        Assert.Contains(genres, genre => genre.GenreName == "APP ONE ONLY");
        Assert.Equal(genres.OrderBy(genre => genre.GenreName, StringComparer.Ordinal), genres);

        var secondBuilder = WebApplication.CreateSlimBuilder();
        secondBuilder.Services.AddApplicationServices().AddPersistenceServices();
        await using var second = secondBuilder.Build();
        second.InitDatabase();
        second.UseGenresApi();
        second.Urls.Add("http://127.0.0.1:0");
        await second.StartAsync();
        using var secondClient = new HttpClient { BaseAddress = new Uri(second.Urls.Single()) };
        using var response = await secondClient.GetAsync("api/v1/genres/by-name?genreName=APP%20ONE%20ONLY");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("books", "/api/v1/books/0")]
    [InlineData("authors", "/api/v1/authors/0")]
    [InlineData("genres", "/api/v1/genres/by-name?genreName=REFERENCE%20GENRE")]
    public async Task CreateEndpointReturnsARootedResourceLocation(string resource, string expected)
    {
        await using var services = new ServiceCollection()
            .AddMitMediator()
            .AddScoped<IRequestHandler<CreateAuthorCommand, Author>, CreateAuthorStub>()
            .AddScoped<IRequestHandler<CreateBookCommand, Book>, CreateBookStub>()
            .AddScoped<IRequestHandler<CreateGenreCommand, Genre>, CreateGenreStub>()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        var location = resource switch
        {
            "books" => Assert.IsType<Created<BookResponse>>(await BooksApi.CreateBookAsync(
                mediator, new CreateBookCommand { Title = "Reference book", GenreName = "Fantasy" },
                CancellationToken.None)).Location,
            "authors" => Assert.IsType<Created<AuthorResponse>>(await AuthorsApi.CreateAuthorAsync(
                mediator, new CreateAuthorCommand(), CancellationToken.None)).Location,
            "genres" => Assert.IsType<Created<GenreResponse>>(await GenresApi.CreateGenreAsync(
                mediator, new CreateGenreCommand(), CancellationToken.None)).Location,
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };
        Assert.Equal(expected, location);
    }

    [Theory]
    [InlineData("api/v1/books")]
    [InlineData("api/v1/authors")]
    [InlineData("api/v1/genres")]
    public async Task BooksSampleLocationRetrievesTheCreatedResource(string route)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddApplicationServices().AddPersistenceServices();
        await using var app = builder.Build();
        app.InitDatabase();
        app.UseAuthorsApi().UseBooksApi().UseGenresApi();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        object payload = route switch
        {
            "api/v1/books" => new { Title = "Reference book", AuthorId = 1, GenreName = "Science Fiction" },
            "api/v1/authors" => new { FirstName = "Review", LastName = "Author" },
            "api/v1/genres" => new { GenreName = "Reference / Genre" },
            _ => throw new ArgumentOutOfRangeException(nameof(route))
        };

        var (status, resource) = await CreatedResourceExercise.ReadCreatedResourceAsync(
            client, route, payload, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Object, resource.ValueKind);
        if (route == "api/v1/genres")
        {
            Assert.Equal("REFERENCE / GENRE", resource.GetProperty("genreName").GetString());
            using var unknown = await client.GetAsync($"{route}/by-name?genreName=UNKNOWN");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }

    [Fact]
    public async Task UpdatePersistsBookRelationshipsAndValidatesPaging()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddApplicationServices().AddPersistenceServices();
        await using var app = builder.Build();
        app.InitDatabase();
        app.UseCustomExceptionsHandler();
        app.UseBooksApi().UseAuthorsApi();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var updated = await client.PutAsJsonAsync("api/v1/books/1",
            new { Title = "Review", AuthorId = 2, GenreName = "Fantasy" });
        updated.EnsureSuccessStatusCode();
        var book = await client.GetFromJsonAsync<JsonElement>("api/v1/books/1");
        Assert.Equal("REVIEW", book.GetProperty("title").GetString());
        Assert.Equal(2, book.GetProperty("author").GetProperty("authorId").GetInt32());
        Assert.Equal("FANTASY", book.GetProperty("genre").GetProperty("genreName").GetString());
        foreach (var route in new[] { "api/v1/books", "api/v1/authors" })
        {
            Assert.Equal(10, (await client.GetFromJsonAsync<JsonElement[]>(route))!.Length);
            using var invalid = await client.GetAsync(route + "?limit=101");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        }
    }

    private sealed class CreateAuthorStub : IRequestHandler<CreateAuthorCommand, Author>
    {
        public ValueTask<Author> HandleAsync(CreateAuthorCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new Author("Review", "Author"));
    }

    private sealed class CreateBookStub : IRequestHandler<CreateBookCommand, Book>
    {
        public ValueTask<Book> HandleAsync(CreateBookCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new Book("Reference book", new Author("Review", "Author"), new Genre("Fantasy")));
    }

    private sealed class CreateGenreStub : IRequestHandler<CreateGenreCommand, Genre>
    {
        public ValueTask<Genre> HandleAsync(CreateGenreCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new Genre("Reference Genre"));
    }
}

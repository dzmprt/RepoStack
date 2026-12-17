using Books.Application.UseCase.Books.Commands.CreateBook;
using Books.Application.UseCase.Books.Commands.DeleteBook;
using Books.Application.UseCase.Books.Commands.UpdateBook;
using Books.Application.UseCase.Books.Queries.GetBook;
using Books.Application.UseCase.Books.Queries.GetBooksByFilter;
using Books.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MitMediator;

namespace Books.WebApi.Endpoints;

/// <summary>
/// Books api endpoints.
/// </summary>
public static class BooksApi
{
    private const string _tag = "books";

    private const string _apiUrl = "api";

    private const string _version = "v1";

    /// <summary>
    /// Maps the routes for books.
    /// </summary>
    /// <param name="app">
    /// The application that hosts the endpoints.
    /// </param>
    /// <returns>
    /// The application with the routes registered.
    /// </returns>
    public static WebApplication UseBooksApi(this WebApplication app)
    {
        var books = app.MapGroup($"/{_apiUrl}/{_version}/{_tag}")
            .AddEndpointFilter<TransactionFilter>()
            .WithTags(_tag)
            .WithGroupName(_version);

        #region Queries

        books.MapGet("/{bookId:int}", GetBookByIdAsync)
            .WithName("GetBookById")
            .WithSummary("Gets a book by id.");

        books.MapGet("/", GetBooksByFilterAsync)
            .WithName("GetBooks")
            .WithSummary("Gets books matching an optional text filter.");

        #endregion

        #region Commands

        books.MapPost("/", CreateBookAsync)
            .WithName("CreateBook")
            .WithSummary("Creates a book.");

        books.MapPut("/{bookId:int}", UpdateBookAsync)
            .WithName("UpdateBook")
            .WithSummary("Updates a book.");

        books.MapDelete("/{bookId:int}", DeleteBookAsync)
            .WithName("DeleteBook")
            .WithSummary("Deletes a book.");

        #endregion

        return app;
    }

    private static async ValueTask<Ok<Book>> GetBookByIdAsync(
        [FromServices] IMediator mediator,
        [FromRoute] int bookId,
        CancellationToken cancellationToken)
    {
        var book = await mediator.SendAsync<GetBookQuery, Book>(new GetBookQuery
        {
            BookId = bookId,
        }, cancellationToken);
        return TypedResults.Ok(book);
    }

    private static async ValueTask<Ok<Book[]>> GetBooksByFilterAsync(
        [FromServices] IMediator mediator,
        [FromQuery] int? limit,
        [FromQuery] int? offset,
        [FromQuery] string? freeText,
        CancellationToken cancellationToken)
    {
        var books = await mediator.SendAsync<GetBooksByFilterQuery, Book[]>(new GetBooksByFilterQuery
        {
            Limit = limit,
            Offset = offset,
            FreeText = freeText
        }, cancellationToken);
        return TypedResults.Ok(books);
    }

    private static async ValueTask<Created<Book>> CreateBookAsync(
        [FromServices] IMediator mediator,
        [FromBody] CreateBookCommand command,
        CancellationToken cancellationToken)
    {
        var book = await mediator.SendAsync<CreateBookCommand, Book>(command, cancellationToken);
        return TypedResults.Created($"/api/v1/books/{book.BookId}", book);
    }

    private static async ValueTask<Ok<Book>> UpdateBookAsync(
        [FromServices] IMediator mediator,
        [FromRoute] int bookId,
        [FromBody] UpdateBookPayload payload,
        CancellationToken cancellationToken)
    {
        var book = await mediator.SendAsync<UpdateBookCommand, Book>(
            payload.CreateCommand(bookId),
            cancellationToken);
        return TypedResults.Ok(book);
    }

    private static async ValueTask<NoContent> DeleteBookAsync(
        [FromServices] IMediator mediator,
        [FromRoute] int bookId,
        CancellationToken cancellationToken)
    {
        await mediator.SendAsync(new DeleteBookCommand() { BookId = bookId }, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Update book payload.
    /// </summary>
    private sealed record UpdateBookPayload
    {
        /// <summary>
        /// Gets the version returned when the client last read the resource.
        /// </summary>
        public required int Version { get; init; }

        /// <summary>
        /// Title.
        /// </summary>
        public required string Title { get; init; }

        /// <summary>
        /// Author id.
        /// </summary>
        public int AuthorId { get; init; }

        /// <summary>
        /// Genre.
        /// </summary>
        public required string GenreName { get; init; }

        /// <summary>
        /// Combines the route identifier and the submitted values into an update command.
        /// </summary>
        public UpdateBookCommand CreateCommand(int bookId)
        {
            return new UpdateBookCommand()
            {
                Version = Version,
                GenreName = GenreName,
                Title = Title,
                AuthorId = AuthorId,
                BookId = bookId
            };
        }
    }
}

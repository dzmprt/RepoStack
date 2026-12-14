using Books.Application.UseCase.Books.Commands.CreateBook;
using Books.Application.UseCase.Books.Commands.UnpublishBook;
using Books.Application.UseCase.Books.Commands.UpdateBook;
using Books.Application.UseCase.Books.Queries.GetBook;
using Books.Application.UseCase.Books.Queries.GetBooksByFilter;
using Books.Domain;
using Microsoft.AspNetCore.Mvc;
using MitMediator;

namespace Books.WebApi.Endpoints;

/// <summary>
/// Books api endpoints.
/// </summary>
public static class BooksApi
{
    private const string Tag = "books";

    private const string ApiUrl = "api";

    private const string Version = "v1";

    /// <summary>
    /// Use books api endpoints.
    /// </summary>
    /// <param name="app"><see cref="WebApplication"/>.</param>
    /// <returns><see cref="WebApplication"/>.</returns>
    public static WebApplication UseBooksApi(this WebApplication app)
    {
        #region Queries

        app.MapGet($"{ApiUrl}/{Version}/{Tag}/{{bookId:int}}", GetBookByIdAsync)
            .WithTags(Tag)
            .WithName("Get book by id.")
            .WithGroupName(Version)
            .Produces<BookResponse>();

        app.MapGet($"{ApiUrl}/{Version}/{Tag}", GetBooksByFilterAsync)
            .WithTags(Tag)
            .WithName("Get books by filter.")
            .WithGroupName(Version)
            .Produces<BookResponse[]>();

        #endregion

        #region Commands

        app.MapPost($"{ApiUrl}/{Version}/{Tag}", CreateBookAsync)
            .WithTags(Tag)
            .WithName("Create book.")
            .WithGroupName(Version)
            .Produces<BookResponse>(StatusCodes.Status201Created);

        app.MapPut($"{ApiUrl}/{Version}/{Tag}/{{bookId:int}}", UpdateBookAsync)
            .WithTags(Tag)
            .WithName("Update book.")
            .WithGroupName(Version)
            .Produces<BookResponse>();

        app.MapPost($"{ApiUrl}/{Version}/{Tag}/{{bookId:int}}/unpublish", UnpublishBookAsync)
            .WithTags(Tag)
            .WithName("Unpublish book.")
            .WithGroupName(Version);

        #endregion

        return app;
    }

    private static async ValueTask<BookResponse> GetBookByIdAsync([FromServices] IMediator mediator, [FromRoute] int bookId, CancellationToken cancellationToken)
    {
        return BookResponse.From(await mediator.SendAsync<GetBookQuery, Book>(new GetBookQuery()
        {
            BookId = bookId,
        }, cancellationToken));
    }

    private static async ValueTask<BookResponse[]> GetBooksByFilterAsync([FromServices] IMediator mediator, [FromQuery] int? limit, [FromQuery] int? offset, [FromQuery] string? freeText, CancellationToken cancellationToken)
    {
        return (await mediator.SendAsync<GetBooksByFilterQuery, Book[]>(new GetBooksByFilterQuery()
        {
            Limit = limit,
            Offset = offset,
            FreeText = freeText
        }, cancellationToken)).Select(BookResponse.From).ToArray();
    }

    internal static async ValueTask<IResult> CreateBookAsync([FromServices] IMediator mediator, [FromBody] CreateBookCommand command, CancellationToken cancellationToken)
    {
        var book = await mediator.SendAsync<CreateBookCommand, Book>(command, cancellationToken);
        return TypedResults.Created($"/{ApiUrl}/{Version}/{Tag}/{book.BookId}", BookResponse.From(book));
    }

    private static async ValueTask<IResult> UpdateBookAsync([FromServices] IMediator mediator, [FromRoute] int bookId, [FromBody] UpdateBookPayload payload, CancellationToken cancellationToken)
    {
        var book = await mediator.SendAsync<UpdateBookCommand, Book>(payload.CreateCommand(bookId), cancellationToken);
        return TypedResults.Ok(BookResponse.From(book));
    }

    private static async ValueTask<IResult> UnpublishBookAsync([FromServices] IMediator mediator, [FromRoute] int bookId, CancellationToken cancellationToken)
    {
        await mediator.SendAsync(new UnpublishBookCommand() { BookId = bookId }, cancellationToken);
        return TypedResults.Ok();
    }

    /// <summary>
    /// Update author payload.
    /// </summary>
    class UpdateBookPayload
    {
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

        public UpdateBookCommand CreateCommand(int bookId)
        {
            return new UpdateBookCommand()
            {
                GenreName = GenreName,
                Title = Title,
                AuthorId = AuthorId,
                BookId = bookId
            };
        }
    }
}
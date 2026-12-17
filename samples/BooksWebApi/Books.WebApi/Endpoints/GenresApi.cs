using Books.Application.Exceptions;
using Books.Application.UseCase.Genres.Commands.CreateGenre;
using Books.Application.UseCase.Genres.Commands.DeleteGenre;
using Books.Application.UseCase.Genres.Queries.GetGenres;
using Books.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MitMediator;

namespace Books.WebApi.Endpoints;

/// <summary>
/// Genres api endpoints.
/// </summary>
public static class GenresApi
{
    private const string _tag = "genres";

    private const string _apiUrl = "api";

    private const string _version = "v1";

    /// <summary>
    /// Maps the routes for genres.
    /// </summary>
    /// <param name="app">
    /// The application that hosts the endpoints.
    /// </param>
    /// <returns>
    /// The application with the routes registered.
    /// </returns>
    public static WebApplication UseGenresApi(this WebApplication app)
    {
        var genres = app.MapGroup($"/{_apiUrl}/{_version}/{_tag}")
            .AddEndpointFilter<TransactionFilter>()
            .WithTags(_tag)
            .WithGroupName(_version);

        #region Queries

        genres.MapGet("/", GetGenresAsync)
            .WithName("GetGenres")
            .WithSummary("Gets all genres or one genre by name.");

        #endregion

        #region Commands

        genres.MapPost("/", CreateGenreAsync)
            .WithName("CreateGenre")
            .WithSummary("Creates a genre.");

        genres.MapDelete("/", DeleteGenreAsync)
            .WithName("DeleteGenre")
            .WithSummary("Deletes a genre.");

        #endregion

        return app;
    }

    private static async ValueTask<Results<Ok<Genre[]>, Ok<Genre>>> GetGenresAsync(
        [FromQuery] string? genreName,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var query = new GetGenresQuery { GenreName = genreName };
        var genres = await mediator.SendAsync<GetGenresQuery, Genre[]>(query, cancellationToken);
        if (genreName is null)
        {
            return TypedResults.Ok(genres);
        }

        return TypedResults.Ok(genres.SingleOrDefault() ?? throw new NotFoundException());
    }

    private static async ValueTask<Created<Genre>> CreateGenreAsync(
        [FromServices] IMediator mediator,
        [FromBody] CreateGenreCommand command,
        CancellationToken cancellationToken)
    {
        var genre = await mediator.SendAsync<CreateGenreCommand, Genre>(command, cancellationToken);
        return TypedResults.Created($"/api/v1/genres?genreName={Uri.EscapeDataString(genre.GenreName)}", genre);
    }

    private static async ValueTask<NoContent> DeleteGenreAsync(
        [FromServices] IMediator mediator,
        [FromQuery] string genreName,
        CancellationToken cancellationToken)
    {
        await mediator.SendAsync(new DeleteGenreCommand() { GenreName = genreName }, cancellationToken);
        return TypedResults.NoContent();
    }
}

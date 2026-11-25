using Books.Application.UseCase.Genres.Commands.CreateGenre;
using Books.Application.UseCase.Genres.Commands.DeleteGenre;
using Books.Application.UseCase.Genres.Queries.GetGenre;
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
    private const string Tag = "genres";

    private const string ApiUrl = "api";

    private const string Version = "v1";
    private const string GenreByNamePath = $"/{ApiUrl}/{Version}/{Tag}/by-name";

    /// <summary>
    /// Use genres api endpoints.
    /// </summary>
    /// <param name="app"></param>
    /// <returns></returns>
    public static WebApplication UseGenresApi(this WebApplication app)
    {
        #region Queries

        app.MapGet($"{ApiUrl}/{Version}/{Tag}", GetAllGenresAsync)
            .WithTags(Tag)
            .WithName("Get all genres.")
            .WithGroupName(Version)
            .Produces<Genre[]>();

        app.MapGet(GenreByNamePath, GetGenreByNameAsync)
            .WithTags(Tag)
            .WithName("Get genre by name.")
            .WithGroupName(Version)
            .WithSummary("Retrieve a single genre by its stored name.");

        #endregion

        #region Commands

        app.MapPost($"{ApiUrl}/{Version}/{Tag}", CreateGenreAsync)
            .WithTags(Tag)
            .WithName("Create genre.")
            .WithGroupName(Version)
            .Produces<Genre>();

        app.MapDelete($"{ApiUrl}/{Version}/{Tag}", DeleteGenreAsync)
            .WithTags(Tag)
            .WithName("Delete genre.")
            .WithGroupName(Version);

        #endregion

        return app;
    }

    private static ValueTask<Genre[]> GetAllGenresAsync([FromServices] IMediator mediator, CancellationToken cancellationToken)
    {
        return mediator.SendAsync<GetGenresQuery, Genre[]>(new GetGenresQuery(), cancellationToken);
    }

    private static async ValueTask<Results<Ok<GenreResponse>, NotFound>> GetGenreByNameAsync(
        [FromServices] IMediator mediator, [FromQuery] string genreName, CancellationToken cancellationToken)
    {
        var genre = await mediator.SendAsync<GetGenreQuery, Genre?>(new GetGenreQuery(genreName), cancellationToken);
        return genre is null ? TypedResults.NotFound() : TypedResults.Ok(new GenreResponse(genre.GenreName));
    }

    /// <summary>A genre identified by its stored name.</summary>
    public sealed record GenreResponse(string GenreName);

    internal static async ValueTask<IResult> CreateGenreAsync([FromServices] IMediator mediator, [FromBody] CreateGenreCommand command, CancellationToken cancellationToken)
    {
        var genre = await mediator.SendAsync<CreateGenreCommand, Genre>(command, cancellationToken);
        return TypedResults.Created($"{GenreByNamePath}?genreName={Uri.EscapeDataString(genre.GenreName)}", genre);
    }

    private static async ValueTask<IResult> DeleteGenreAsync([FromServices] IMediator mediator, [FromQuery] string genreName, CancellationToken cancellationToken)
    {
        await mediator.SendAsync(new DeleteGenreCommand() { GenreName = genreName }, cancellationToken);
        return TypedResults.Ok();
    }
}
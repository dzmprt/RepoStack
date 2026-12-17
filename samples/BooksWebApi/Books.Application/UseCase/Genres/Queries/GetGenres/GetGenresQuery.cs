using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Genres.Queries.GetGenres;

/// <summary>
/// Get genres query.
/// </summary>
public struct GetGenresQuery : IRequest<Genre[]>
{
    /// <summary>Gets the optional genre name to look up.</summary>
    public string? GenreName { get; init; }
}
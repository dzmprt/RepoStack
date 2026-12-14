using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Genres.Queries.GetGenres;

/// <summary>
/// Handler for <see cref="GetGenresQuery"/>.
/// </summary>
internal sealed class GetGenresQueryHandler(IProvider<Genre> _genreProvider) : IRequestHandler<GetGenresQuery, Genre[]>
{
    /// <inheritdoc/>
    public ValueTask<Genre[]> HandleAsync(GetGenresQuery request, CancellationToken cancellationToken)
    {
        var query = new Query<Genre>(orderings: [new QueryOrder<Genre, string>(g => g.GenreName)]);
        return _genreProvider.ToArrayAsync(query, cancellationToken);
    }
}
using RepoStack;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Genres.Queries.GetGenres;

/// <summary>
/// Handler for <see cref="GetGenresQuery"/>.
/// </summary>
internal sealed class GetGenresQueryHandler : IRequestHandler<GetGenresQuery, Genre[]>
{
    private readonly IProvider<Genre> _genreProvider;
    
    /// <summary>
    /// Initializes a new instance of <see cref="GetGenresQueryHandler"/>.
    /// </summary>
    /// <param name="genreProvider">
    /// Genre provider.
    /// </param>
    public GetGenresQueryHandler(IProvider<Genre> genreProvider)
    {
        _genreProvider = genreProvider;
    }
    
    /// <summary>
    /// Retrieves the genres.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask<Genre[]> HandleAsync(GetGenresQuery request, CancellationToken cancellationToken)
    {
        if (request.GenreName is null)
        {
            return _genreProvider.ToArrayAsync(cancellationToken);
        }

        var name = Genre.NormalizeName(request.GenreName);
        return _genreProvider.ToArrayAsync(genre => genre.GenreName == name, cancellationToken);
    }
}
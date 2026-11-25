using Books.Application.DbQueries;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Genres.Queries.GetGenre;

internal sealed class GetGenreQueryHandler(IProvider<Genre> genreProvider)
    : IRequestHandler<GetGenreQuery, Genre?>
{
    public ValueTask<Genre?> HandleAsync(GetGenreQuery request, CancellationToken cancellationToken) =>
        genreProvider.FirstOrDefaultAsync(new GenreByNameQuery(request.GenreName), cancellationToken);
}

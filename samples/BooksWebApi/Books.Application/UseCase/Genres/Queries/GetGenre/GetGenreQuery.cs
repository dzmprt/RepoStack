using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Genres.Queries.GetGenre;

public sealed record GetGenreQuery(string GenreName) : IRequest<Genre?>;

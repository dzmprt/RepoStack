using Books.Domain;
using FluentValidation;

namespace Books.Application.UseCase.Genres.Queries.GetGenres;

internal sealed class GetGenresQueryValidator : AbstractValidator<GetGenresQuery>
{
    public GetGenresQueryValidator()
    {
        RuleFor(query => query.GenreName).NotEmpty().MaximumLength(Genre.MaxGenreNameLength)
            .When(query => query.GenreName is not null);
    }
}

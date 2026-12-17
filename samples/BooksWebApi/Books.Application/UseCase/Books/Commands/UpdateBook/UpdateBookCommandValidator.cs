using Books.Domain;
using FluentValidation;

namespace Books.Application.UseCase.Books.Commands.UpdateBook;

/// <summary>
/// Validator for <see cref="UpdateBookCommand"/>
/// </summary>
public class UpdateBookCommandValidator : AbstractValidator<UpdateBookCommand>
{
    /// <summary>
    /// Initializes a new instance of <see cref="UpdateBookCommandValidator"/>.
    /// </summary>
    public UpdateBookCommandValidator()
    {
        RuleFor(c => c.BookId).GreaterThan(0);
        RuleFor(c => c.Version).GreaterThan(0);
        RuleFor(c => c.Title).NotEmpty().MaximumLength(Book.MaxTitleLength);
        RuleFor(c => c.AuthorId).GreaterThan(0);
        RuleFor(c => c.GenreName).NotEmpty().MaximumLength(Genre.MaxGenreNameLength);
    }
}
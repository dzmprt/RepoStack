using Books.Domain;
using FluentValidation;

namespace Books.Application.UseCase.Authors.Commands.UpdateAuthor;

/// <summary>
/// Validator for <see cref="UpdateAuthorCommand"/>.
/// </summary>
internal sealed class UpdateAuthorCommandValidator : AbstractValidator<UpdateAuthorCommand>
{
    /// <summary>
    /// Initializes a new instance of <see cref="UpdateAuthorCommandValidator"/>.
    /// </summary>
    public UpdateAuthorCommandValidator()
    {
        RuleFor(c => c.AuthorId).GreaterThan(0);
        RuleFor(c => c.Version).GreaterThan(0);
        RuleFor(author => author.FirstName).NotEmpty().MaximumLength(Author.MaxNameLength);
        RuleFor(author => author.LastName).NotEmpty().MaximumLength(Author.MaxNameLength);
    }
}
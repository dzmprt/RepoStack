using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Authors.Commands.UpdateAuthor;

/// <summary>
/// Handler for <see cref="UpdateAuthorCommand"/>.
/// </summary>
internal sealed class UpdateAuthorCommandHandler : IRequestHandler<UpdateAuthorCommand, Author>
{
    private readonly IRepository<Author> _authorRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="UpdateAuthorCommandHandler"/>.
    /// </summary>
    /// <param name="authorRepository">
    /// Author repository.
    /// </param>
    public UpdateAuthorCommandHandler(IRepository<Author> authorRepository)
    {
        _authorRepository = authorRepository;
    }

    /// <summary>
    /// Checks the supplied version and updates the author.
    /// </summary>
    /// <inheritdoc/>
    /// <returns>
    /// The updated author.
    /// </returns>
    public async ValueTask<Author> HandleAsync(UpdateAuthorCommand command, CancellationToken cancellationToken)
    {
        var author = await _authorRepository.FirstOrDefaultAsync(q => q.AuthorId == command.AuthorId, cancellationToken);
        if (author is null)
        {
            throw new NotFoundException();
        }
        author.UpdateName(command.FirstName, command.LastName);
        await _authorRepository.UpdateAsync(
            author,
            optimisticLock => optimisticLock.Version == command.Version,
            cancellationToken);
        return author;
    }
}
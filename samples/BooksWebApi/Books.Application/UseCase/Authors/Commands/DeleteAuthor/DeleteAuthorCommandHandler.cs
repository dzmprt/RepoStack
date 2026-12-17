using RepoStack;
using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Authors.Commands.DeleteAuthor;

/// <summary>
/// Handler for <see cref="DeleteAuthorCommand"/>.
/// </summary>
internal sealed class DeleteAuthorCommandHandler : IRequestHandler<DeleteAuthorCommand>
{
    private readonly IRepository<Author> _authorRepository;
    
    /// <summary>
    /// Initializes a new instance of <see cref="DeleteAuthorCommandHandler"/>.
    /// </summary>
    /// <param name="authorRepository">
    /// Author repository.
    /// </param>
    public DeleteAuthorCommandHandler(IRepository<Author> authorRepository)
    {
        _authorRepository = authorRepository;
    }
    
    /// <summary>
    /// Finds and deletes the author.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Unit> HandleAsync(DeleteAuthorCommand command, CancellationToken cancellationToken)
    {
        var author = await _authorRepository.FirstOrDefaultAsync(q => q.AuthorId == command.AuthorId, cancellationToken);
        if (author is null)
        {
            throw new NotFoundException();
        }
        author.MarkDeleted();
        await _authorRepository.DeleteAsync(a => a.AuthorId == author.AuthorId, cancellationToken);
        return Unit.Value;
    }
}
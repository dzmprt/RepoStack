using RepoStack;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Authors.Commands.CreateAuthor;

/// <summary>
/// Handler for <see cref="CreateAuthorCommand"/>.
/// </summary>
internal sealed class CreateAuthorCommandHandler : IRequestHandler<CreateAuthorCommand, Author>
{
    private readonly IRepository<Author> _authorRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="CreateAuthorCommandHandler"/>.
    /// </summary>
    /// <param name="authorRepository">
    /// Author repository.
    /// </param>
    public CreateAuthorCommandHandler(IRepository<Author> authorRepository)
    {
        _authorRepository = authorRepository;
    }
    
    /// <summary>
    /// Creates and saves the author.
    /// </summary>
    /// <inheritdoc/>
    /// <returns>
    /// The created author.
    /// </returns>
    public async ValueTask<Author> HandleAsync(CreateAuthorCommand command, CancellationToken cancellationToken)
    {
        var author = new Author(command.FirstName, command.LastName);
        await _authorRepository.AddAsync(author, cancellationToken);
        return author;
    }
}
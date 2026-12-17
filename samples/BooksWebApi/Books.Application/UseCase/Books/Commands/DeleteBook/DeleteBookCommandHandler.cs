using Books.Application.UseCase.Authors.Commands.DeleteAuthor;
using RepoStack;
using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Books.Commands.DeleteBook;

/// <summary>
/// Handler for <see cref="DeleteBookCommand"/>.
/// </summary>
internal sealed class DeleteBookCommandHandler : IRequestHandler<DeleteBookCommand>
{
    private readonly IRepository<Book> _booksRepository;
    
    /// <summary>
    /// Initializes a new instance of <see cref="DeleteBookCommandHandler"/>.
    /// </summary>
    /// <param name="booksRepository">
    /// Books repository.
    /// </param>
    public DeleteBookCommandHandler(IRepository<Book> booksRepository)
    {
        _booksRepository = booksRepository;
    }
    
    /// <summary>
    /// Finds and deletes the book.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Unit> HandleAsync(DeleteBookCommand command, CancellationToken cancellationToken)
    {
        var book = await _booksRepository
            .FirstOrDefaultAsync(q => q.BookId == command.BookId, cancellationToken);
        if (book is null)
        {
            throw new NotFoundException();
        }
        book.MarkDeleted();
        await _booksRepository.DeleteAsync(b => b.BookId == book.BookId, cancellationToken);
        return Unit.Value;
    }
}
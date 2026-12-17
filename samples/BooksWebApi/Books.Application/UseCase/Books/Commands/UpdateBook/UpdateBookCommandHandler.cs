using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Books.Commands.UpdateBook;

/// <summary>
/// Handler for <see cref="UpdateBookCommand"/>
/// </summary>
/// <remarks>
/// Initializes a new instance of <see cref="UpdateBookCommandHandler"/>.
/// </remarks>
/// <param name="booksRepository">
/// Books repository.
/// </param>
/// <param name="authorsRepository">
/// Authors repository.
/// </param>
/// <param name="genresRepository">
/// Genres repository.
/// </param>
public class UpdateBookCommandHandler(
    IRepository<Book> booksRepository,
    IRepository<Author> authorsRepository,
    IRepository<Genre> genresRepository) : IRequestHandler<UpdateBookCommand, Book>
{
    private readonly IRepository<Book> _booksRepository = booksRepository;

    private readonly IRepository<Author> _authorsRepository = authorsRepository;

    private readonly IRepository<Genre> _genresRepository = genresRepository;

    /// <summary>
    /// Checks the supplied version and updates the book.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Book> HandleAsync(UpdateBookCommand request, CancellationToken cancellationToken)
    {
        var book = await _booksRepository
            .FirstOrDefaultAsync(
                b => b.BookId == request.BookId,
                cancellationToken);

        if (book is null)
        {
            throw new NotFoundException();
        }

        var author = await _authorsRepository
            .FirstOrDefaultAsync(
                a => a.AuthorId == request.AuthorId,
                cancellationToken);

        if (author is null)
        {
            throw new BadOperationException("Author not found");
        }

        var genreName = Genre.NormalizeName(request.GenreName);
        var genre = await _genresRepository
            .FirstOrDefaultAsync(g => g.GenreName == genreName, cancellationToken);

        if (genre is null)
        {
            throw new BadOperationException("Genre not found");
        }

        book.Update(request.Title, author, genre);

        await _booksRepository
            .UpdateAsync(
                book,
                optimisticLock => optimisticLock.Version == request.Version,
                cancellationToken);
        return book;
    }
}

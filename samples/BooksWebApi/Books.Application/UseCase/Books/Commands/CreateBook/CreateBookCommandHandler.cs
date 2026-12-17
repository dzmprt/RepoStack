using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Books.Commands.CreateBook;

/// <summary>
/// Handler for <see cref="CreateBookCommand"/>
/// </summary>
/// <remarks>
/// Initializes a new instance of <see cref="CreateBookCommandHandler"/>.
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
public class CreateBookCommandHandler(
    IRepository<Book> booksRepository,
    IRepository<Author> authorsRepository,
    IRepository<Genre> genresRepository) : IRequestHandler<CreateBookCommand, Book>
{
    private readonly IRepository<Book> _booksRepository = booksRepository;
    private readonly IRepository<Author> _authorsRepository = authorsRepository;
    private readonly IRepository<Genre> _genresRepository = genresRepository;

    /// <summary>
    /// Creates and saves the book.
    /// </summary>
    /// <inheritdoc/>
    /// <returns>
    /// The created book.
    /// </returns>
    public async ValueTask<Book> HandleAsync(CreateBookCommand request, CancellationToken cancellationToken)
    {
        var author = await _authorsRepository
            .FirstOrDefaultAsync(a => a.AuthorId == request.AuthorId, cancellationToken) ??
            throw new BadOperationException("Author not found");

        var genreName = Genre.NormalizeName(request.GenreName);
        var genre = await _genresRepository
            .FirstOrDefaultAsync(g => g.GenreName == genreName, cancellationToken) ?? throw new BadOperationException("Genre not found");

        var book = new Book(request.Title, author, genre);
        await _booksRepository.AddAsync(book, cancellationToken);
        return book;
    }
}

using RepoStack;
using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Books.Queries.GetBook;

/// <summary>
/// Handler for <see cref="GetBookQuery"/>.
/// </summary>
internal sealed class GetBookQueryHandler : IRequestHandler<GetBookQuery, Book>
{
    private readonly IProvider<Book> _bookProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="GetBookQueryHandler"/>.
    /// </summary>
    /// <param name="bookProvider">
    /// Books provider.
    /// </param>
    public GetBookQueryHandler(IProvider<Book> bookProvider)
    {
        _bookProvider = bookProvider;
    }
    
    /// <summary>
    /// Retrieves the book.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Book> HandleAsync(GetBookQuery query, CancellationToken cancellationToken)
    {
        var book = await _bookProvider.FirstOrDefaultAsync(q => q.BookId == query.BookId, cancellationToken);
        if (book is null)
        {
            throw new NotFoundException();
        }

        return book;
    }
}
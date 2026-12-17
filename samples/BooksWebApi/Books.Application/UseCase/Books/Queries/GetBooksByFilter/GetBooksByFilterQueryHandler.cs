using Books.Application.UseCase.Authors.Queries.GetAuthorsByFilter;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Books.Queries.GetBooksByFilter;

/// <summary>
/// Handler for <see cref="GetBooksByFilterQuery"/>.
/// </summary>
internal sealed class GetBooksByFilterQueryHandler : IRequestHandler<GetBooksByFilterQuery, Book[]>
{
    private readonly IProvider<Book> _booksProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="GetBooksByFilterQueryHandler"/>.
    /// </summary>
    /// <param name="booksProvider">
    /// Books provider.
    /// </param>
    public GetBooksByFilterQueryHandler(IProvider<Book> booksProvider)
    {
        _booksProvider = booksProvider;
    }

    /// <summary>
    /// Retrieves the books matching the requested filter and page.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Book[]> HandleAsync(GetBooksByFilterQuery request, CancellationToken cancellationToken)
    {
        var freeText = request.FreeText?.Trim().ToUpperInvariant();

        return await _booksProvider.ToArrayAsync(
            freeText is null
                ? null
                : q => q.Author.FirstName.Contains(freeText) ||
                        q.Author.LastName.Contains(freeText) ||
                        q.Title.Contains(freeText) ||
                        q.Genre.GenreName.Contains(freeText),
            new QueryOrder<Book, int>(q => q.BookId),
            request.Limit,
            request.Offset,
            cancellationToken);
    }
}
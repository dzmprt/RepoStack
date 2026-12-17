using RepoStack;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Authors.Queries.GetAuthorsByFilter;

/// <summary>
/// Handler for <see cref="GetAuthorsByFilterQuery"/>.
/// </summary>
internal sealed class GetAuthorsByFilterQueryHandler : IRequestHandler<GetAuthorsByFilterQuery, Author[]>
{
    private readonly IProvider<Author> _authorProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="GetAuthorsByFilterQueryHandler"/>.
    /// </summary>
    /// <param name="authorProvider">
    /// Author provider.
    /// </param>
    public GetAuthorsByFilterQueryHandler(IProvider<Author> authorProvider)
    {
        _authorProvider = authorProvider;
    }
    
    /// <summary>
    /// Retrieves the authors matching the requested filter and page.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask<Author[]> HandleAsync(GetAuthorsByFilterQuery request, CancellationToken cancellationToken)
    {
        var freeText = request.FreeText?.Trim().ToUpperInvariant();
        return _authorProvider.ToArrayAsync(
            freeText is null
                ? null
                : q => q.FirstName.Contains(freeText) || q.LastName.Contains(freeText),
            new QueryOrder<Author, int>(a => a.AuthorId),
            request.Limit,
            request.Offset,
            cancellationToken
        );
    }
}
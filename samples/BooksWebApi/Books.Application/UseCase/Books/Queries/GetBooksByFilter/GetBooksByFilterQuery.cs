using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Books.Queries.GetBooksByFilter;

/// <summary>
/// Get books query.
/// </summary>
public struct GetBooksByFilterQuery : IRequest<Book[]>
{
    /// <summary>
    /// Gets the maximum number of results to return.
    /// </summary>
    public int? Limit { get; init; }
    
    /// <summary>
    /// Gets the number of matching rows to skip.
    /// </summary>
    public int? Offset { get; init; }
    
    /// <summary>
    /// Gets the optional search text.
    /// </summary>
    public string? FreeText { get; init; }
}
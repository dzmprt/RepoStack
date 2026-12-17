using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Authors.Queries.GetAuthorsByFilter;

/// <summary>
/// Get authors query.
/// </summary>
public struct GetAuthorsByFilterQuery : IRequest<Author[]>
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
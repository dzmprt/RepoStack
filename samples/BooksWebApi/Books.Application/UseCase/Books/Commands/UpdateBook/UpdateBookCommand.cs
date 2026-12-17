using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Books.Commands.UpdateBook;

/// <summary>
/// Update book command.
/// </summary>
public struct UpdateBookCommand : IRequest<Book>
{
    /// <summary>
    /// Version returned by the last read.
    /// </summary>
    public required int Version { get; init; }

    /// <summary>
    /// Book id.
    /// </summary>
    public int BookId { get; init; }
    
    /// <summary>
    /// Title.
    /// </summary>
    public required string Title { get; init; }
    
    /// <summary>
    /// Author id.
    /// </summary>
    public int AuthorId { get; init; }
    
    /// <summary>
    /// Genre.
    /// </summary>
    public required string GenreName { get; init; }

}
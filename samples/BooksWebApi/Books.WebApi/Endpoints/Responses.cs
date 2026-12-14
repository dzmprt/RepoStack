using Books.Domain;

namespace Books.WebApi.Endpoints;

internal sealed record AuthorResponse(int AuthorId, string FirstName, string LastName, bool IsDeleted)
{
    internal static AuthorResponse From(Author author) =>
        new(author.AuthorId, author.FirstName, author.LastName, author.IsDeleted);
}

internal sealed record GenreResponse(string GenreName)
{
    internal static GenreResponse From(Genre genre) => new(genre.GenreName);
}

internal sealed record BookResponse(int BookId, string Title, AuthorResponse Author, GenreResponse Genre, bool IsPublished)
{
    internal static BookResponse From(Book book) =>
        new(book.BookId, book.Title, AuthorResponse.From(book.Author), GenreResponse.From(book.Genre), book.IsPublished);
}

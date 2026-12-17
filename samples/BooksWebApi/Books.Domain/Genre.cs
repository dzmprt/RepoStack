using Books.Domain.Events;

namespace Books.Domain;

/// <summary>
/// Book genre.
/// </summary>
public class Genre : DomainEntity
{
    /// <summary>
    /// Max genre name length.
    /// </summary>
    public const int MaxGenreNameLength = 1000;

    /// <summary>
    /// Genre name.
    /// </summary>
    public string GenreName { get; private set; } = null!;

    private Genre() { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Genre"/>.
    /// </summary>
    /// <param name="genreName">
    /// The name to trim and normalize.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Incorrect name.
    /// </exception>
    public Genre(string genreName)
    {
        GenreName = NormalizeName(genreName);
        AddDomainEvent(new GenreCreatedDomainEvent(this));
    }

    /// <summary>
    /// Validates a genre name and returns the trimmed, uppercase key used for storage and lookup.
    /// </summary>
    public static string NormalizeName(string genreName)
    {
        if (string.IsNullOrWhiteSpace(genreName))
        {
            throw new ArgumentException($"{nameof(genreName)} is empty.", nameof(genreName));
        }
        var normalizedName = genreName.Trim().ToUpperInvariant();
        if (normalizedName.Length > MaxGenreNameLength)
        {
            throw new ArgumentException($"{nameof(genreName)} cannot exceed {MaxGenreNameLength} characters.", nameof(genreName));
        }
        return normalizedName;
    }

    /// <summary>
    /// Marks the genre as deleted.
    /// </summary>
    public void MarkDeleted()
    {
        AddDomainEvent(new GenreDeletedDomainEvent(GenreName));
    }
}
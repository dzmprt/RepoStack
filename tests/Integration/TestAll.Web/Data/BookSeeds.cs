using TestAll.Web.Models;

namespace TestAll.Web.Data;

public static class BookSeeds
{
    public static Book[] Create() =>
    [
        new()
        {
            Id = 1, Title = "1984", Genre = "Dystopian", Year = 1949,
            Price = 12.50m, Pages = 328, AuthorId = 1
        },
        new()
        {
            Id = 2, Title = "Animal Farm", Genre = "Satire", Year = 1945,
            Price = 9.90m, Pages = 112, AuthorId = 1, Subtitle = "A Fairy Story"
        },
        new()
        {
            Id = 3, Title = "A Wizard of Earthsea", Genre = "Fantasy", Year = 1968,
            Price = 14.00m, Pages = 205, AuthorId = 2
        },
        new()
        {
            Id = 4, Title = "The Dispossessed", Genre = "Science Fiction", Year = 1974,
            Price = 13.75m, Pages = 387, AuthorId = 2, Subtitle = "An Ambiguous Utopia"
        },
        new()
        {
            Id = 5, Title = "Frankenstein", Genre = "Gothic", Year = 1818,
            Price = 11.25m, Pages = 280, AuthorId = 3
        },
        new()
        {
            Id = 6, Title = "The Left Hand of Darkness", Genre = "Science Fiction", Year = 1969,
            Price = 15.50m, Pages = 304, AuthorId = 2
        }
    ];
}

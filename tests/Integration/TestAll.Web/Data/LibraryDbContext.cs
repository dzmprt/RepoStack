using Microsoft.EntityFrameworkCore;
using TestAll.Web.Models;

namespace TestAll.Web.Data;

public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<Book> Books => Set<Book>();

    public DbSet<Author> Authors => Set<Author>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Author>(entity =>
        {
            entity.HasKey(author => author.Id);
            entity.Property(author => author.Name).HasMaxLength(120).IsRequired();
        });

        modelBuilder.Entity<Book>(entity =>
        {
            entity.HasKey(book => book.Id);
            entity.Property(book => book.Title).HasMaxLength(200).IsRequired();
            entity.Property(book => book.Genre).HasMaxLength(80).IsRequired();
            entity.Property(book => book.Subtitle).HasMaxLength(200);
            entity.Property(book => book.Price).HasPrecision(10, 2);
            entity.HasIndex(book => new { book.Genre, book.Year });
        });

        modelBuilder.Entity<Author>().HasData(
            new Author { Id = 1, Name = "George Orwell" },
            new Author { Id = 2, Name = "Ursula K. Le Guin" },
            new Author { Id = 3, Name = "Mary Shelley" });

        modelBuilder.Entity<Book>().HasData(
            new Book
            {
                Id = 1,
                Title = "1984",
                Genre = "Dystopian",
                Year = 1949,
                Price = 12.50m,
                Pages = 328,
                AuthorId = 1
            },
            new Book
            {
                Id = 2,
                Title = "Animal Farm",
                Genre = "Satire",
                Subtitle = "A Fairy Story",
                Year = 1945,
                Price = 9.90m,
                Pages = 112,
                AuthorId = 1
            },
            new Book
            {
                Id = 3,
                Title = "A Wizard of Earthsea",
                Genre = "Fantasy",
                Year = 1968,
                Price = 14.00m,
                Pages = 205,
                AuthorId = 2
            },
            new Book
            {
                Id = 4,
                Title = "The Dispossessed",
                Genre = "Science Fiction",
                Subtitle = "An Ambiguous Utopia",
                Year = 1974,
                Price = 13.75m,
                Pages = 387,
                AuthorId = 2
            },
            new Book
            {
                Id = 5,
                Title = "Frankenstein",
                Genre = "Gothic",
                Year = 1818,
                Price = 11.25m,
                Pages = 280,
                AuthorId = 3
            },
            new Book
            {
                Id = 6,
                Title = "The Left Hand of Darkness",
                Genre = "Science Fiction",
                Year = 1969,
                Price = 15.50m,
                Pages = 304,
                AuthorId = 2
            });
    }
}

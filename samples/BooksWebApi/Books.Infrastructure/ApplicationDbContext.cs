using System.Reflection;
using Books.Domain;
using Microsoft.EntityFrameworkCore;

namespace Books.Infrastructure;

/// <summary>
/// Stores authors, books and genres.
/// </summary>
/// <param name="options">The database context options.</param>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) :
    DbContext(options)
{
    /// <summary>
    /// Authors.
    /// </summary>
    public DbSet<Author> Authors { get; set; }

    /// <summary>
    /// Genres.
    /// </summary>
    public DbSet<Genre> Genres { get; set; }

    /// <summary>
    /// Books.
    /// </summary>
    public DbSet<Book> Books { get; set; }

    /// <summary>
    /// Applies the entity configurations from the infrastructure assembly.
    /// </summary>
    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }
}

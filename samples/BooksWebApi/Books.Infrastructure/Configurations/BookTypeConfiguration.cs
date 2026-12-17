using Books.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Books.Infrastructure.Configurations;

/// <summary>
/// Book type configuration.
/// </summary>
public class BookTypeConfiguration : IEntityTypeConfiguration<Book>
{
    /// <summary>
    /// Configures the EF Core mapping for <see cref="Book"/>.
    /// </summary>
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Book> builder)
    {
        builder.HasKey(e => e.BookId);
        builder.Ignore(e => e.DomainEvents);
        builder.Property(e => e.Title).IsRequired().HasMaxLength(Book.MaxTitleLength);
        builder.Navigation(e => e.Author).IsRequired().AutoInclude();
        builder.Navigation(e => e.Genre).IsRequired().AutoInclude();
    }
}

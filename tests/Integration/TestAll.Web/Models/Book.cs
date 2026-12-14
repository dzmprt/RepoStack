using System.ComponentModel.DataAnnotations.Schema;

namespace TestAll.Web.Models;

public sealed class Book
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; }

    public required string Title { get; set; }

    public required string Genre { get; set; }

    public string? Subtitle { get; set; }

    public int Year { get; set; }

    public decimal Price { get; set; }

    public long Pages { get; set; }

    public int AuthorId { get; set; }

    [NotMapped]
    public Author? Author { get; set; }
}

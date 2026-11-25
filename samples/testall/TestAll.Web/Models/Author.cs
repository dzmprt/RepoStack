using System.ComponentModel.DataAnnotations.Schema;

namespace TestAll.Web.Models;

public sealed class Author
{
    public int Id { get; set; }

    public required string Name { get; set; }

    [NotMapped]
    public ICollection<Book> Books { get; set; } = [];
}

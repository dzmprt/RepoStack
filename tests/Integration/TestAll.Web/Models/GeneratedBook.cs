using System.ComponentModel.DataAnnotations.Schema;

namespace TestAll.Web.Models;

public sealed class GeneratedBook
{
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public required string Title { get; set; }
}

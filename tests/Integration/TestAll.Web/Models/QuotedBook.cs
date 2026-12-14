using System.ComponentModel.DataAnnotations.Schema;

namespace TestAll.Web.Models;

[Table("quoted_books", Schema = "dbo")]
public sealed class QuotedBook
{
    [Column("Id")]
    public int Id { get; set; }

    [Column("SELECT label")]
    public int SelectLabel { get; set; }

    [Column("row_number")]
    public int RowNumber { get; set; }
}

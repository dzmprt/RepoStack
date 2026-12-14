using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TestAll.Web.Migrations
{
    /// <inheritdoc />
    public partial class InitialLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Authors",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Authors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Books",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Genre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Subtitle = table.Column<string>(
                        type: "character varying(200)",
                        maxLength: 200,
                        nullable: true),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Pages = table.Column<long>(type: "bigint", nullable: false),
                    AuthorId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Books", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Authors",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { 1, "George Orwell" },
                    { 2, "Ursula K. Le Guin" },
                    { 3, "Mary Shelley" }
                });

            migrationBuilder.InsertData(
                table: "Books",
                columns: new[]
                {
                    "Id", "AuthorId", "Genre", "Pages", "Price", "Subtitle", "Title", "Year"
                },
                values: new object[,]
                {
                    { 1, 1, "Dystopian", 328L, 12.50m, null, "1984", 1949 },
                    { 2, 1, "Satire", 112L, 9.90m, "A Fairy Story", "Animal Farm", 1945 },
                    { 3, 2, "Fantasy", 205L, 14.00m, null, "A Wizard of Earthsea", 1968 },
                    { 4, 2, "Science Fiction", 387L, 13.75m, "An Ambiguous Utopia", "The Dispossessed", 1974 },
                    { 5, 3, "Gothic", 280L, 11.25m, null, "Frankenstein", 1818 },
                    { 6, 2, "Science Fiction", 304L, 15.50m, null, "The Left Hand of Darkness", 1969 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Books_Genre_Year",
                table: "Books",
                columns: new[] { "Genre", "Year" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Authors");

            migrationBuilder.DropTable(
                name: "Books");
        }
    }
}

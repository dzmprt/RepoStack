using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;

namespace RepoStack.Tests;

public sealed class RelationalMaterializationTests
{
    private sealed class Row
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
        public string? Label { get; set; }
        public DayOfWeek? Day { get; set; }
        [NotMapped] public int Ignored { get; set; } = 42;
    }

    private sealed class Summary(long id)
    {
        public long Id { get; } = id;
        public string? Label { get; set; }
        public DayOfWeek Day;
        public List<int> Values { get; } = [];
    }

    private static DataTableReader Reader(params object[] values)
    {
        using var table = new DataTable();
        foreach (var value in values)
            table.Columns.Add(null, value is DBNull ? typeof(string) : value.GetType());
        table.Rows.Add(values);
        var reader = table.CreateDataReader();
        Assert.True(reader.Read());
        return reader;
    }

    [Fact]
    public void EntitiesReadMappedColumnsInOrderAndConvertNullableEnums()
    {
        using var reader = Reader(12, DBNull.Value, 3);
        var row = EntityMaterializer<Row>.Read(reader);
        Assert.Equal(12, row.Id);
        Assert.Null(row.Label);
        Assert.Equal(DayOfWeek.Wednesday, row.Day);
        Assert.Equal(42, row.Ignored);
    }

    [Fact]
    public void ProjectionConsumesConstructorArgumentsThenPropertiesAndFields()
    {
        Expression<Func<Row, Summary>> selector = row => new Summary(row.Id)
            { Label = row.Label, Day = row.Day!.Value };
        var expressions = ProjectionMaterializer<Summary>.GetExpressions(selector.Body);
        Assert.Equal([typeof(long), typeof(string), typeof(DayOfWeek)], expressions.Select(e => e.Type));
        using var reader = Reader(19, "row", 5);
        var result = ProjectionMaterializer<Summary>.Materialize(reader, selector.Body);
        Assert.Equal(19, result.Id);
        Assert.Equal("row", result.Label);
        Assert.Equal(DayOfWeek.Friday, result.Day);
    }

    [Fact]
    public void UnsupportedCollectionInitializersFailBeforeExecutingSql()
    {
        Expression<Func<Row, Summary>> selector = row => new Summary(row.Id) { Values = { row.Id } };
        Assert.Throws<NotSupportedException>(() => ProjectionMaterializer<Summary>.GetExpressions(selector.Body));
    }

    [Fact]
    public void ScalarsDistinguishDatabaseNullFromDefaultValues()
    {
        using var reader = Reader(DBNull.Value, 0, "text");
        Assert.Null(ProjectionMaterializer<long?>.Read<long?>(reader, 0));
        Assert.Throws<InvalidOperationException>(() => ProjectionMaterializer<int>.Read<int>(reader, 0));
        Assert.Equal(0L, ProjectionMaterializer<long>.Read<long>(reader, 1));
        Assert.Equal("text", ProjectionMaterializer<string>.Read<string>(reader, 2));
    }

    [Fact]
    public void OnlyGeneratedUnsetKeysCanRepeatInAnUpsert()
    {
        Row[] pending = [new(), new()];
        RelationalMapping<Row>.ValidateKeys(pending, upsert: true);
        Assert.Throws<ArgumentException>(() => RelationalMapping<Row>.ValidateKeys(pending, upsert: false));
        Assert.Throws<ArgumentException>(() => RelationalMapping<Row>.ValidateKeys(
            [new() { Id = 5 }, new() { Id = 5 }], upsert: true));
    }
}

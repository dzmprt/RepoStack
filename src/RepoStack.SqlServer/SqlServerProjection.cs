using System.Linq.Expressions;
using Microsoft.Data.SqlClient;

namespace RepoStack.SqlServer;

internal sealed class SqlServerProjection<TEntity, TResult> where TEntity : class
{
    private readonly Func<SqlDataReader, TResult> materialize;

    private SqlServerProjection(
        string sql,
        IReadOnlyList<string> expressions,
        IReadOnlyList<(string Name, object? Value)> parameters,
        Func<SqlDataReader, TResult> materialize)
    {
        Sql = sql;
        Expressions = expressions;
        Parameters = parameters;
        this.materialize = materialize;
    }

    public string Sql { get; }
    public IReadOnlyList<string> Expressions { get; }
    public IReadOnlyList<(string Name, object? Value)> Parameters { get; }
    public TResult Materialize(SqlDataReader reader) => materialize(reader);

    public static SqlServerProjection<TEntity, TResult> Create(
        Expression<Func<TEntity, TResult>> selector,
        SqlServerMetadata<TEntity> metadata)
    {
        ArgumentNullException.ThrowIfNull(selector);

        var body = SqlServerExpressionTranslator<TEntity>.StripConvert(selector.Body);
        var isEntityProjection = body == selector.Parameters[0];
        var expressions = isEntityProjection
            ? metadata.Properties
                .Select(property => (Expression)Expression.MakeMemberAccess(selector.Parameters[0], property.Property))
                .ToList()
            : ProjectionMaterializer<TResult>.GetExpressions(body);
        if (expressions.Count == 0)
        {
            expressions.Add(Expression.Constant(true));
        }

        var translated = expressions
            .Select((expression, index) =>
                new SqlServerExpressionTranslator<TEntity>(
                    Expression.Lambda(expression, selector.Parameters[0]),
                    metadata,
                    $"s{index}_").TranslateScalar(expression))
            .ToArray();
        var parameters = translated.SelectMany(value => value.Parameters).ToArray();
        var sql = string.Join(", ", translated.Select(value => value.Sql));

        return new SqlServerProjection<TEntity, TResult>(
            sql,
            translated.Select(value => value.Sql).ToArray(),
            parameters,
            reader => isEntityProjection
                ? (TResult)(object)EntityMaterializer<TEntity>.Read(reader)
                : ProjectionMaterializer<TResult>.Materialize(reader, body));
    }

    internal static object? ConvertValue(object? value, Type targetType) =>
        ProjectionMaterializer<TResult>.ConvertValue(value, targetType);
}

using System.Linq.Expressions;
using Npgsql;

namespace RepoStack.PostgreSQL;

internal sealed class PostgreSqlProjection<TEntity, TResult> where TEntity : class
{
    private readonly Func<NpgsqlDataReader, TResult> materialize;

    private PostgreSqlProjection(
        string sql,
        IReadOnlyList<string> expressions,
        IReadOnlyList<(string Name, object? Value)> parameters,
        Func<NpgsqlDataReader, TResult> materialize)
    {
        Sql = sql;
        Expressions = expressions;
        Parameters = parameters;
        this.materialize = materialize;
    }

    public string Sql { get; }

    public IReadOnlyList<string> Expressions { get; }

    public IReadOnlyList<(string Name, object? Value)> Parameters { get; }

    public TResult Materialize(NpgsqlDataReader reader) => materialize(reader);

    public static PostgreSqlProjection<TEntity, TResult> Create(
        Expression<Func<TEntity, TResult>> selector,
        PostgreSqlMetadata<TEntity> metadata)
    {
        ArgumentNullException.ThrowIfNull(selector);

        var body = PostgreSqlExpressionTranslator<TEntity>.StripConvert(selector.Body);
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
                new PostgreSqlExpressionTranslator<TEntity>(
                    Expression.Lambda(expression, selector.Parameters[0]),
                    metadata,
                    $"s{index}_").Translate(expression))
            .ToArray();
        var parameters = translated.SelectMany(value => value.Parameters).ToArray();
        var sql = string.Join(", ", translated.Select(value => value.Sql));

        return new PostgreSqlProjection<TEntity, TResult>(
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

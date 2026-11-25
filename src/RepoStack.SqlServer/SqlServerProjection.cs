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
            : GetExpressions(body);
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
                ? (TResult)(object)MaterializeEntity(reader, metadata)
                : Materialize(reader, body, expressions.Count));
    }

    private static List<Expression> GetExpressions(Expression body) =>
        body switch
        {
            MemberInitExpression init => init.NewExpression.Arguments
                .Concat(init.Bindings.Select(binding => binding is MemberAssignment assignment
                    ? assignment.Expression
                    : throw new NotSupportedException(
                        $"Projection binding '{binding.BindingType}' is not supported by SQL Server.")))
                .ToList(),
            NewExpression @new => @new.Arguments.ToList(),
            _ => [body]
        };

    private static TResult Materialize(SqlDataReader reader, Expression body, int valueCount)
    {
        var values = Enumerable.Range(0, valueCount).Select(reader.GetValue).ToArray();
        return body switch
        {
            NewExpression @new => (TResult)CreateNew(@new, values, 0),
            MemberInitExpression init => CreateMemberInit(init, values),
            _ => ConvertValue<TResult>(values[0])
        };
    }

    private static TResult CreateMemberInit(MemberInitExpression init, object?[] values)
    {
        var currentIndex = 0;
        var target = CreateNew(init.NewExpression, values, ref currentIndex);
        foreach (var binding in init.Bindings)
        {
            if (binding is not MemberAssignment assignment)
            {
                throw new NotSupportedException(
                    $"Projection binding '{binding.BindingType}' is not supported by SQL Server.");
            }

            var value = ConvertValue(values[currentIndex++], assignment.Expression.Type);
            switch (assignment.Member)
            {
                case System.Reflection.PropertyInfo property:
                    property.SetValue(target, value);
                    break;
                case System.Reflection.FieldInfo field:
                    field.SetValue(target, value);
                    break;
                default:
                    throw new NotSupportedException(
                        $"Projection member '{assignment.Member.Name}' cannot be assigned.");
            }
        }

        return (TResult)target;
    }

    private static object CreateNew(NewExpression expression, object?[] values, int startIndex)
    {
        var index = startIndex;
        return CreateNew(expression, values, ref index);
    }

    private static object CreateNew(
        NewExpression expression,
        object?[] values,
        ref int currentIndex)
    {
        if (expression.Constructor is null)
        {
            throw new NotSupportedException(
                $"Projection type '{expression.Type.Name}' requires a constructor.");
        }

        var arguments = new object?[expression.Arguments.Count];
        for (var index = 0; index < expression.Arguments.Count; index++)
        {
            arguments[index] = ConvertValue(values[currentIndex++], expression.Arguments[index].Type);
        }

        return expression.Constructor.Invoke(arguments);
    }

    internal static TValue ConvertValue<TValue>(object? value) =>
        (TValue)ConvertValue(value, typeof(TValue))!;

    internal static TEntity MaterializeEntity(
        SqlDataReader reader,
        SqlServerMetadata<TEntity> metadata)
    {
        var entity = Activator.CreateInstance<TEntity>();
        for (var index = 0; index < metadata.Properties.Count; index++)
        {
            var property = metadata.Properties[index];
            property.Property.SetValue(
                entity,
                ConvertValue(reader.GetValue(index), property.Property.PropertyType));
        }

        return entity;
    }

    internal static object? ConvertValue(object? value, Type targetType)
    {
        if (value is null or DBNull)
        {
            if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) is null)
            {
                throw new InvalidOperationException(
                    $"Cannot materialize database NULL as non-nullable '{targetType.FullName}'.");
            }

            return null;
        }

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsInstanceOfType(value))
        {
            return value;
        }

        if (underlying.IsEnum)
        {
            return Enum.ToObject(underlying, value);
        }

        return Convert.ChangeType(value, underlying);
    }
}

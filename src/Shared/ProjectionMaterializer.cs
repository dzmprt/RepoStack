using System.Data.Common;
using System.Linq.Expressions;

namespace RepoStack;

internal static class ProjectionMaterializer<TResult>
{
    internal static List<Expression> GetExpressions(Expression body) =>
        body switch
        {
            MemberInitExpression init => init.NewExpression.Arguments
                .Concat(init.Bindings
                    .Select(binding => binding is MemberAssignment assignment
                        ? assignment.Expression
                        : throw new NotSupportedException(
                            $"Projection binding '{binding.BindingType}' is not supported.")))
                .ToList(),
            NewExpression @new => @new.Arguments.ToList(),
            _ => [body]
        };

    internal static TResult Materialize(DbDataReader reader, Expression body) =>
        body switch
        {
            NewExpression constructor => (TResult)CreateNew(constructor, reader),
            MemberInitExpression init => CreateMemberInit(init, reader),
            _ => Read<TResult>(reader, 0)
        };

    private static TResult CreateMemberInit(MemberInitExpression init, DbDataReader reader)
    {
        var target = CreateNew(init.NewExpression, reader);
        var currentIndex = init.NewExpression.Arguments.Count;
        foreach (var binding in init.Bindings)
        {
            if (binding is not MemberAssignment assignment)
            {
                throw new NotSupportedException($"Projection binding '{binding.BindingType}' is not supported.");
            }

            var value = ConvertValue(reader.GetValue(currentIndex++), assignment.Expression.Type);
            switch (assignment.Member)
            {
                case System.Reflection.PropertyInfo property:
                    property.SetValue(target, value);
                    break;
                case System.Reflection.FieldInfo field:
                    field.SetValue(target, value);
                    break;
                default:
                    throw new NotSupportedException($"Projection member '{assignment.Member.Name}' cannot be assigned.");
            }
        }

        return (TResult)target;
    }

    private static object CreateNew(NewExpression expression, DbDataReader reader)
    {
        if (expression.Constructor is null)
        {
            throw new NotSupportedException(
                $"Projection type '{expression.Type.Name}' requires a constructor.");
        }

        var arguments = new object?[expression.Arguments.Count];
        for (var index = 0; index < expression.Arguments.Count; index++)
        {
            arguments[index] = ConvertValue(reader.GetValue(index), expression.Arguments[index].Type);
        }

        return expression.Constructor.Invoke(arguments);
    }

    internal static TValue Read<TValue>(DbDataReader reader, int index)
    {
        // Only use a typed getter when the driver reports an exact CLR match.
        // Otherwise preserve the provider's conversion and database NULL semantics.
        if (typeof(TValue).IsValueType && reader.GetFieldType(index) == typeof(TValue) &&
            !reader.IsDBNull(index))
            return reader.GetFieldValue<TValue>(index);

        var value = reader.GetValue(index);
        return value is not DBNull && value is TValue typed ? typed : (TValue)ConvertValue(value, typeof(TValue))!;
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

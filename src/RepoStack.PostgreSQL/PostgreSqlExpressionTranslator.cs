using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Translates supported LINQ expression trees into parameterized PostgreSQL expressions.
/// </summary>
internal sealed class PostgreSqlExpressionTranslator<TEntity> where TEntity : class
{
    private const string DotNetWhitespaceCharacters =
        "\t\n\v\f\r \u0085\u00A0\u1680" +
        "\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A" +
        "\u2028\u2029\u202F\u205F\u3000";

    private readonly PostgreSqlMetadata<TEntity> metadata;
    private readonly ParameterExpression parameter;
    private readonly string parameterPrefix;
    private readonly List<(string Name, object? Value)> parameters = [];

    public PostgreSqlExpressionTranslator(
        LambdaExpression expression,
        PostgreSqlMetadata<TEntity> metadata,
        string parameterPrefix = "p")
    {
        ArgumentNullException.ThrowIfNull(expression);
        this.metadata = metadata;
        this.parameterPrefix = parameterPrefix;

        if (expression.Parameters.Count != 1 || expression.Parameters[0].Type != typeof(TEntity))
        {
            throw new NotSupportedException(
                $"The PostgreSQL translator expects a single {typeof(TEntity).Name} parameter.");
        }

        parameter = expression.Parameters[0];
    }

    public PostgreSqlTranslation Translate(Expression expression)
    {
        var sql = TranslateExpression(expression);
        return new PostgreSqlTranslation(sql, parameters);
    }

    private string TranslateExpression(Expression expression)
    {
        expression = StripConvert(expression);
        return expression switch
        {
            BinaryExpression binary => TranslateBinary(binary),
            MemberExpression member when
                member.Member.Name == "HasValue" &&
                member.Expression is not null &&
                Nullable.GetUnderlyingType(member.Expression.Type) is not null =>
                $"({TranslateExpression(member.Expression)} IS NOT NULL)",
            MemberExpression member when
                member.Member.Name == "Value" &&
                member.Expression is not null &&
                Nullable.GetUnderlyingType(member.Expression.Type) is not null =>
                TranslateExpression(member.Expression),
            MemberExpression member when
                member.Member.Name == nameof(string.Length) &&
                member.Expression is not null &&
                member.Expression.Type == typeof(string) &&
                ReferencesEntityParameter(member.Expression) =>
                $"CHAR_LENGTH({TranslateExpression(member.Expression)})",
            MemberExpression member when member.Expression == parameter =>
                metadata.GetProperty(member.Member).QuotedColumnName,
            MemberExpression member when !ReferencesEntityParameter(member) =>
                AddParameter(Evaluate(member)),
            MemberExpression member => throw new NotSupportedException(
                $"Member '{member.Member.Name}' cannot be translated as a PostgreSQL expression."),
            ConstantExpression constant => AddParameter(constant.Value),
            MethodCallExpression call => TranslateMethodCall(call),
            UnaryExpression conversion when IsTruncatingIntConversion(conversion) =>
                $"CAST(TRUNC({TranslateExpression(conversion.Operand)}) AS integer)",
            UnaryExpression conversion when GetIntegralWideningType(conversion) is { } sqlType =>
                $"CAST({TranslateExpression(conversion.Operand)} AS {sqlType})",
            UnaryExpression { NodeType: ExpressionType.Negate } unary
                when unary.Method is null || unary.Method.DeclaringType == typeof(decimal) =>
                $"(-({TranslateExpression(unary.Operand)}))",
            UnaryExpression { NodeType: ExpressionType.Not } unary =>
                IsBoolean(unary.Type)
                    ? $"(NOT {TranslateBoolean(StripConvert(unary.Operand))})"
                    : $"(~{TranslateExpression(unary.Operand)})",
            ConditionalExpression conditional =>
                $"(CASE WHEN {TranslateBoolean(conditional.Test)} " +
                $"THEN {TranslateExpression(conditional.IfTrue)} " +
                $"ELSE {TranslateExpression(conditional.IfFalse)} END)",
            ParameterExpression value when value == parameter =>
                throw new NotSupportedException("A whole entity cannot be translated as a SQL scalar expression."),
            NewExpression or MemberInitExpression =>
                throw new NotSupportedException("Nested object construction is not supported in SQL predicates."),
            _ => throw new NotSupportedException($"Expression node '{expression.NodeType}' is not supported by PostgreSQL.")
        };
    }

    private string TranslateBinary(BinaryExpression binary)
    {
        if (IsBoolean(binary.Type) && binary.NodeType == ExpressionType.ExclusiveOr)
        {
            return $"({TranslateExpression(binary.Left)} <> {TranslateExpression(binary.Right)})";
        }

        if (IsBoolean(binary.Type) &&
            binary.NodeType is ExpressionType.AndAlso or ExpressionType.And or ExpressionType.OrElse or ExpressionType.Or)
        {
            var operation = binary.NodeType is ExpressionType.AndAlso or ExpressionType.And ? "AND" : "OR";
            return $"({TranslateBoolean(binary.Left)} {operation} {TranslateBoolean(binary.Right)})";
        }

        if (binary.NodeType == ExpressionType.Coalesce)
        {
            return $"COALESCE({TranslateExpression(binary.Left)}, {TranslateExpression(binary.Right)})";
        }

        if (binary.NodeType == ExpressionType.Add && binary.Type == typeof(string))
        {
            return $"(COALESCE(CAST({TranslateExpression(binary.Left)} AS text), '') || " +
                   $"COALESCE(CAST({TranslateExpression(binary.Right)} AS text), ''))";
        }

        var operationSymbol = binary.NodeType switch
        {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "<>",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            ExpressionType.Add => "+",
            ExpressionType.Subtract => "-",
            ExpressionType.Multiply => "*",
            ExpressionType.Divide => "/",
            ExpressionType.Modulo => "%",
            ExpressionType.And => "&",
            ExpressionType.Or => "|",
            ExpressionType.ExclusiveOr when IsIntegral(binary.Type) => "#",
            _ => throw new NotSupportedException($"Binary operator '{binary.NodeType}' is not supported by PostgreSQL.")
        };

        if (binary.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
        {
            return TranslateNullAwareEquality(
                binary.Left,
                binary.Right,
                binary.NodeType == ExpressionType.NotEqual);
        }

        var leftSql = TranslateExpression(binary.Left);
        var rightSql = TranslateExpression(binary.Right);
        var comparison = $"({leftSql} {operationSymbol} {rightSql})";
        return binary.IsLifted && binary.Type == typeof(bool)
            ? $"COALESCE({comparison}, FALSE)"
            : comparison;
    }

    private static bool IsBoolean(Type type) => type == typeof(bool) || type == typeof(bool?);

    private static bool IsIntegral(Type type) =>
        QueryExpressionRewriter.IsIntegral(Nullable.GetUnderlyingType(type) ?? type);

    private string TranslateBoolean(Expression expression)
    {
        var sql = TranslateExpression(expression);
        if (expression is MemberExpression member &&
            (member.Type == typeof(bool) || member.Type == typeof(bool?)) &&
            member.Expression == parameter)
        {
            return $"{sql} = TRUE";
        }

        return sql;
    }

    private string TranslateMethodCall(MethodCallExpression call)
    {
        if (call.Method.DeclaringType == typeof(string) && call.Object is not null)
        {
            var value = TranslateExpression(call.Object);
            if ((call.Method.Name is nameof(string.Contains) or nameof(string.StartsWith) or
                    nameof(string.EndsWith) or nameof(string.Equals)) &&
                call.Arguments.Count != 1)
            {
                throw new NotSupportedException(
                    $"String method overload '{call.Method.Name}' is not supported by PostgreSQL.");
            }

            if (call.Method.Name is nameof(string.ToLower) or nameof(string.ToUpper) or nameof(string.Trim) &&
                call.Arguments.Count != 0)
            {
                throw new NotSupportedException(
                    $"String method overload '{call.Method.Name}' is not supported by PostgreSQL.");
            }

            if (call.Method.Name == nameof(string.Equals))
            {
                return TranslateNullAwareEquality(call.Object, call.Arguments[0]);
            }

            var argument = call.Arguments.Count > 0
                ? TranslateExpression(call.Arguments[0])
                : null;
            return call.Method.Name switch
            {
                nameof(string.Contains) => $"(POSITION({argument!} IN {value}) > 0)",
                nameof(string.StartsWith) => $"(POSITION({argument!} IN {value}) = 1)",
                nameof(string.EndsWith) =>
                    $"({value} LIKE ('%' || {EscapeLikePattern(argument!)}) ESCAPE '!')",
                nameof(string.ToLower) => $"LOWER({value})",
                nameof(string.ToUpper) => $"UPPER({value})",
                nameof(string.Trim) => $"BTRIM({value})",
                _ => throw new NotSupportedException($"String method '{call.Method.Name}' is not supported by PostgreSQL.")
            };
        }

        if (call.Method.DeclaringType == typeof(string) &&
            call.Method.Name is nameof(string.IsNullOrEmpty) or nameof(string.IsNullOrWhiteSpace) &&
            call.Arguments.Count == 1)
        {
            var value = TranslateExpression(call.Arguments[0]);
            return call.Method.Name == nameof(string.IsNullOrEmpty)
                ? $"({value} IS NULL OR {value} = '')"
                : $"({value} IS NULL OR " +
                  $"BTRIM({value}, '{DotNetWhitespaceCharacters}') = '')";
        }

        if (QueryExpressionRewriter.GetIntegralAnyMembershipValue(call) is { } membershipValue &&
            !ReferencesEntityParameter(call.Arguments[0]) &&
            EvaluateEnumerableSource(call.Arguments[0]) is { } membershipSource)
        {
            return TranslateIn(TranslateExpression(membershipValue), membershipSource);
        }

        if (call.Method.Name == nameof(Enumerable.Contains) &&
            call.Arguments.Count == 2 &&
            call.Arguments[0].Type != typeof(string))
        {
            var source = EvaluateEnumerableSource(call.Arguments[0])
                ?? throw new NotSupportedException("Enumerable.Contains requires an enumerable collection.");
            var value = TranslateExpression(call.Arguments[1]);
            return TranslateIn(value, source);
        }

        if (call.Method.Name == "Contains" &&
            call.Object is not null &&
            call.Arguments.Count == 1 &&
            call.Object.Type != typeof(string) &&
            typeof(IEnumerable).IsAssignableFrom(call.Object.Type))
        {
            var source = Evaluate(call.Object) as IEnumerable
                ?? throw new NotSupportedException("Contains requires an enumerable collection.");
            return TranslateIn(TranslateExpression(call.Arguments[0]), source);
        }

        if (call.Method.Name is "HasValue" or "Value" &&
            call.Object is MemberExpression)
        {
            return TranslateExpression(call.Object);
        }

        if (call.Method.Name == nameof(Equals) && call.Arguments.Count == 2)
        {
            return TranslateNullAwareEquality(call.Arguments[0], call.Arguments[1]);
        }

        if (ReferencesEntityParameter(call))
        {
            throw new NotSupportedException(
                $"Method '{call.Method.DeclaringType?.Name}.{call.Method.Name}' cannot be translated to PostgreSQL.");
        }

        return AddParameter(Evaluate(call));
    }

    private static string EscapeLikePattern(string argument) =>
        $"REPLACE(REPLACE(REPLACE({argument}, '!', '!!'), '%', '!%'), '_', '!_')";

    private string TranslateIn(string valueSql, IEnumerable source)
    {
        var values = new List<string>();
        var containsNull = false;
        foreach (var value in source)
        {
            if (value is null)
            {
                containsNull = true;
            }
            else
            {
                values.Add(AddParameter(value));
            }
        }

        return (containsNull, values.Count) switch
        {
            (true, 0) => $"({valueSql} IS NULL)",
            (true, > 0) =>
                $"({valueSql} IS NULL OR {valueSql} IN ({string.Join(", ", values)}))",
            (false, 0) => "FALSE",
            _ => $"({valueSql} IS NOT NULL AND {valueSql} IN ({string.Join(", ", values)}))"
        };
    }

    private string TranslateNullAwareEquality(
        Expression left,
        Expression right,
        bool negated = false)
    {
        var leftIsNull = IsNull(left);
        var rightIsNull = IsNull(right);
        return (leftIsNull, rightIsNull) switch
        {
            (true, true) => negated ? "FALSE" : "TRUE",
            (true, false) =>
                $"({TranslateExpression(right)} IS {(negated ? "NOT " : string.Empty)}NULL)",
            (false, true) =>
                $"({TranslateExpression(left)} IS {(negated ? "NOT " : string.Empty)}NULL)",
            _ =>
                $"({TranslateExpression(left)} IS {(negated ? string.Empty : "NOT ")}DISTINCT FROM " +
                $"{TranslateExpression(right)})"
        };
    }

    private string AddParameter(object? value)
    {
        value = NormalizeParameterValue(value);
        var name = $"{parameterPrefix}{parameters.Count}";
        parameters.Add((name, value));
        return $"@{name}";
    }

    internal static object? NormalizeParameterValue(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var type = value.GetType();
        return type.IsEnum ? Convert.ChangeType(value, Enum.GetUnderlyingType(type)) : value;
    }

    private bool IsNull(Expression expression)
    {
        expression = StripConvert(expression);
        return expression is ConstantExpression { Value: null } ||
               (!ReferencesEntityParameter(expression) && Evaluate(expression) is null);
    }

    private bool ReferencesEntityParameter(Expression expression) =>
        new EntityParameterDetector(parameter).Detects(expression);

    private sealed class EntityParameterDetector : ExpressionVisitor
    {
        private readonly ParameterExpression parameter;

        public EntityParameterDetector(ParameterExpression parameter)
        {
            this.parameter = parameter;
        }

        public bool Detects(Expression? node)
        {
            base.Visit(node);
            return Found;
        }

        private bool Found { get; set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found |= node == parameter;
            return node;
        }
    }

    internal static Expression StripConvert(Expression expression)
    {
        while (expression is UnaryExpression
               {
                   NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs
               } unary && !IsTruncatingIntConversion(unary) && GetIntegralWideningType(unary) is null)
        {
            expression = unary.Operand;
        }

        return expression;
    }

    private static bool IsTruncatingIntConversion(UnaryExpression expression)
    {
        var source = Nullable.GetUnderlyingType(expression.Operand.Type) ?? expression.Operand.Type;
        return expression.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked &&
               (source == typeof(decimal) || source == typeof(double)) &&
               (Nullable.GetUnderlyingType(expression.Type) ?? expression.Type) == typeof(int);
    }

    private static string? GetIntegralWideningType(UnaryExpression expression)
    {
        if (expression.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked))
        {
            return null;
        }

        var source = Nullable.GetUnderlyingType(expression.Operand.Type) ?? expression.Operand.Type;
        if (source != typeof(int) && source != typeof(long))
        {
            return null;
        }

        var target = Nullable.GetUnderlyingType(expression.Type) ?? expression.Type;
        return source == typeof(int) && target == typeof(long) ? "bigint" :
            target == typeof(double) ? "double precision" :
            target == typeof(decimal) ? "numeric" : null;
    }

    internal static object? Evaluate(Expression expression)
    {
        if (expression is ConstantExpression constant)
        {
            return constant.Value;
        }

        if (expression is MemberExpression member && member.Member is FieldInfo field &&
            member.Expression is ConstantExpression closure)
        {
            return field.GetValue(closure.Value);
        }

        var evaluator = Expression.Lambda<Func<object?>>(
            Expression.Convert(expression, typeof(object))).Compile(preferInterpretation: true);
        return evaluator();
    }

    private IEnumerable? EvaluateEnumerableSource(Expression expression)
    {
        expression = StripConvert(expression);
        // Array.Contains can bind to MemoryExtensions.Contains via a span conversion.
        while (expression is MethodCallExpression { Arguments.Count: 1 } conversion &&
               conversion.Type.IsByRefLike && conversion.Method.Name is "op_Implicit" or "CastUp")
        {
            expression = conversion.Arguments[0];
        }

        return expression.Type.IsByRefLike || ReferencesEntityParameter(expression)
            ? null
            : Evaluate(expression) as IEnumerable;
    }
}

internal sealed record PostgreSqlTranslation(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

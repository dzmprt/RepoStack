using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;

namespace RepoStack.SqlServer;

/// <summary>
/// Translates supported LINQ expression trees into parameterized SQL Server expressions.
/// </summary>
internal sealed class SqlServerExpressionTranslator<TEntity> where TEntity : class
{
    private const string DotNetWhitespaceCharacters =
        "\t\n\v\f\r \u0085\u00A0\u1680" +
        "\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A" +
        "\u2028\u2029\u202F\u205F\u3000";

    private readonly SqlServerMetadata<TEntity> metadata;
    private readonly ParameterExpression parameter;
    private readonly string parameterPrefix;
    private readonly List<(string Name, object? Value)> parameters = [];

    public SqlServerExpressionTranslator(
        LambdaExpression expression,
        SqlServerMetadata<TEntity> metadata,
        string parameterPrefix = "p")
    {
        ArgumentNullException.ThrowIfNull(expression);
        this.metadata = metadata;
        this.parameterPrefix = parameterPrefix;

        if (expression.Parameters.Count != 1 || expression.Parameters[0].Type != typeof(TEntity))
        {
            throw new NotSupportedException(
                $"The SQL Server translator expects a single {typeof(TEntity).Name} parameter.");
        }

        parameter = expression.Parameters[0];
    }

    public SqlServerTranslation Translate(Expression expression) =>
        new(TranslateExpression(expression), parameters);

    internal SqlServerTranslation TranslateScalar(Expression expression) =>
        new(TranslateScalarExpression(expression), parameters);

    private string TranslateScalarExpression(Expression expression)
    {
        expression = StripConvert(expression);
        var sql = TranslateExpression(expression);
        if (!IsBoolean(expression.Type) || RequiresBooleanComparison(expression))
        {
            return sql;
        }

        return expression.Type == typeof(bool?)
            ? $"CAST(CASE WHEN {sql} THEN 1 WHEN NOT ({sql}) THEN 0 END AS bit)"
            : $"CAST(CASE WHEN {sql} THEN 1 ELSE 0 END AS bit)";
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
                $"({TranslateScalarExpression(member.Expression)} IS NOT NULL)",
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
                $"CAST(DATALENGTH(CONVERT(nvarchar(max), {TranslateExpression(member.Expression)})) / 2 AS int)",
            MemberExpression member when member.Expression == parameter =>
                metadata.GetProperty(member.Member).QuotedColumnName,
            MemberExpression member when !ReferencesEntityParameter(member) =>
                AddParameter(Evaluate(member)),
            MemberExpression member => throw new NotSupportedException(
                $"Member '{member.Member.Name}' cannot be translated as a SQL Server expression."),
            ConstantExpression constant => AddParameter(constant.Value),
            MethodCallExpression call => TranslateMethodCall(call),
            UnaryExpression conversion when IsTruncatingIntConversion(conversion) =>
                $"CAST({TranslateExpression(conversion.Operand)} AS int)",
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
                $"THEN {TranslateScalarExpression(conditional.IfTrue)} " +
                $"ELSE {TranslateScalarExpression(conditional.IfFalse)} END)",
            ParameterExpression value when value == parameter =>
                throw new NotSupportedException("A whole entity cannot be translated as a SQL scalar expression."),
            NewExpression or MemberInitExpression =>
                throw new NotSupportedException("Nested object construction is not supported in SQL predicates."),
            _ => throw new NotSupportedException(
                $"Expression node '{expression.NodeType}' is not supported by SQL Server.")
        };
    }

    private string TranslateBinary(BinaryExpression binary)
    {
        if (IsBoolean(binary.Type) && binary.NodeType == ExpressionType.ExclusiveOr)
        {
            return $"({TranslateScalarExpression(binary.Left)} <> {TranslateScalarExpression(binary.Right)})";
        }

        if (IsBoolean(binary.Type) &&
            binary.NodeType is ExpressionType.AndAlso or ExpressionType.And or ExpressionType.OrElse or ExpressionType.Or)
        {
            var operation = binary.NodeType is ExpressionType.AndAlso or ExpressionType.And ? "AND" : "OR";
            return $"({TranslateBoolean(binary.Left)} {operation} {TranslateBoolean(binary.Right)})";
        }

        if (binary.NodeType == ExpressionType.Coalesce)
        {
            return $"COALESCE({TranslateScalarExpression(binary.Left)}, {TranslateScalarExpression(binary.Right)})";
        }

        if (binary.NodeType == ExpressionType.Add && binary.Type == typeof(string))
        {
            return $"CONCAT(CAST({TranslateScalarExpression(binary.Left)} AS nvarchar(max)), " +
                   $"{TranslateScalarExpression(binary.Right)})";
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
            ExpressionType.ExclusiveOr when IsIntegral(binary.Type) => "^",
            _ => throw new NotSupportedException(
                $"Binary operator '{binary.NodeType}' is not supported by SQL Server.")
        };

        if (binary.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
        {
            return TranslateNullAwareEquality(
                binary.Left,
                binary.Right,
                binary.NodeType == ExpressionType.NotEqual);
        }

        var left = TranslateExpression(binary.Left);
        var right = TranslateExpression(binary.Right);
        var comparison = $"({left} {operationSymbol} {right})";
        return binary.IsLifted && binary.Type == typeof(bool)
            ? $"({left} IS NOT NULL AND {right} IS NOT NULL AND {comparison})"
            : comparison;
    }

    private static bool IsBoolean(Type type) => type == typeof(bool) || type == typeof(bool?);

    private static bool IsIntegral(Type type) =>
        QueryExpressionRewriter.IsIntegral(Nullable.GetUnderlyingType(type) ?? type);

    private string TranslateBoolean(Expression expression)
    {
        expression = StripConvert(expression);
        var sql = TranslateExpression(expression);
        if (RequiresBooleanComparison(expression))
        {
            return $"{sql} = 1";
        }

        return sql;
    }

    internal string TranslatePredicate(Expression expression) =>
        TranslateBoolean(expression);

    internal IReadOnlyList<(string Name, object? Value)> Parameters => parameters;

    private static bool RequiresBooleanComparison(Expression expression)
    {
        if (!IsBoolean(expression.Type))
        {
            return false;
        }

        return expression switch
        {
            MemberExpression
            {
                Member.Name: "HasValue",
                Expression: not null
            } member when Nullable.GetUnderlyingType(member.Expression.Type) is not null => false,
            MemberExpression
            {
                Member.Name: "Value",
                Expression: not null
            } member when Nullable.GetUnderlyingType(member.Expression.Type) is not null =>
                RequiresBooleanComparison(StripConvert(member.Expression)),
            MemberExpression or ConstantExpression or ConditionalExpression => true,
            BinaryExpression
            {
                NodeType: ExpressionType.Coalesce
            } => true,
            _ => false
        };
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
                    $"String method overload '{call.Method.Name}' is not supported by SQL Server.");
            }

            if (call.Method.Name is nameof(string.ToLower) or nameof(string.ToUpper) or nameof(string.Trim) &&
                call.Arguments.Count != 0)
            {
                throw new NotSupportedException(
                    $"String method overload '{call.Method.Name}' is not supported by SQL Server.");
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
                nameof(string.Contains) => TranslateSubstring(value, argument!, "> 0"),
                nameof(string.StartsWith) => TranslateSubstring(value, argument!, "= 1"),
                nameof(string.EndsWith) => $"({value} LIKE (N'%' + {EscapeLikePattern(argument!)}) ESCAPE N'!')",
                nameof(string.ToLower) => $"LOWER({value})",
                nameof(string.ToUpper) => $"UPPER({value})",
                nameof(string.Trim) => $"LTRIM(RTRIM({value}))",
                _ => throw new NotSupportedException(
                    $"String method '{call.Method.Name}' is not supported by SQL Server.")
            };
        }

        if (call.Method.DeclaringType == typeof(string) &&
            call.Method.Name is nameof(string.IsNullOrEmpty) or nameof(string.IsNullOrWhiteSpace) &&
            call.Arguments.Count == 1)
        {
            var value = TranslateExpression(call.Arguments[0]);
            return call.Method.Name == nameof(string.IsNullOrEmpty)
                ? $"({value} IS NULL OR DATALENGTH({value}) = 0)"
                : $"({value} IS NULL OR " +
                  $"PATINDEX(N'%[^{DotNetWhitespaceCharacters}]%', {value}) = 0)";
        }

        if (QueryExpressionRewriter.GetIntegralAnyMembershipValue(call) is { } membershipValue &&
            !ReferencesEntityParameter(call.Arguments[0]) &&
            EvaluateEnumerableSource(call.Arguments[0]) is { } membershipSource)
        {
            return TranslateIn(TranslateScalarExpression(membershipValue), membershipSource);
        }

        if (call.Method.Name == nameof(Enumerable.Contains) &&
            call.Arguments.Count == 2 &&
            call.Arguments[0].Type != typeof(string))
        {
            var source = EvaluateEnumerableSource(call.Arguments[0])
                ?? throw new NotSupportedException("Enumerable.Contains requires an enumerable collection.");
            return TranslateIn(TranslateScalarExpression(call.Arguments[1]), source);
        }

        if (call.Method.Name == "Contains" &&
            call.Object is not null &&
            call.Arguments.Count == 1 &&
            call.Object.Type != typeof(string) &&
            typeof(IEnumerable).IsAssignableFrom(call.Object.Type))
        {
            var source = Evaluate(call.Object) as IEnumerable
                ?? throw new NotSupportedException("Contains requires an enumerable collection.");
            return TranslateIn(TranslateScalarExpression(call.Arguments[0]), source);
        }

        if (call.Method.Name is "HasValue" or "Value" && call.Object is MemberExpression)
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
                $"Method '{call.Method.DeclaringType?.Name}.{call.Method.Name}' cannot be translated to SQL Server.");
        }

        var evaluated = AddParameter(Evaluate(call));
        return IsBoolean(call.Type) ? $"({evaluated} = 1)" : evaluated;
    }

    private static string TranslateSubstring(string value, string argument, string comparison)
    {
        // CHARINDEX returns zero for an empty pattern.
        return $"(CHARINDEX({argument}, {value}) {comparison} OR (DATALENGTH({argument}) = 0 AND {value} IS NOT NULL))";
    }

    private static string EscapeLikePattern(string argument) =>
        $"REPLACE(REPLACE(REPLACE(REPLACE({argument}, N'!', N'!!'), N'%', N'!%'), N'_', N'!_'), N'[', N'![')";

    private string TranslateIn(string valueSql, IEnumerable source)
    {
        var values = source.Cast<object?>().ToArray();
        var containsNull = values.Any(value => value is null);
        var nonNullValues = values.Where(value => value is not null).ToArray();
        if (nonNullValues.Length == 0)
        {
            return containsNull ? $"({valueSql} IS NULL)" : "(1 = 0)";
        }

        var json = JsonSerializer.Serialize(nonNullValues);
        var jsonIn = $"({valueSql} IN (SELECT [value] FROM OPENJSON({AddParameter(json)})))";
        return containsNull
            ? $"({valueSql} IS NULL OR {jsonIn})"
            : $"({valueSql} IS NOT NULL AND {jsonIn})";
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
            (true, true) => negated ? "(1 = 0)" : "(1 = 1)",
            (true, false) =>
                $"({TranslateScalarExpression(right)} IS {(negated ? "NOT " : string.Empty)}NULL)",
            (false, true) =>
                $"({TranslateScalarExpression(left)} IS {(negated ? "NOT " : string.Empty)}NULL)",
            _ => TranslateColumnEquality(
                TranslateScalarExpression(left),
                TranslateScalarExpression(right),
                negated)
        };
    }

    private static string TranslateColumnEquality(string left, string right, bool negated)
    {
        var equality =
            $"(({left} = {right} AND {left} IS NOT NULL AND {right} IS NOT NULL) " +
            $"OR ({left} IS NULL AND {right} IS NULL))";
        return negated ? $"(NOT {equality})" : equality;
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
        var target = Nullable.GetUnderlyingType(expression.Type) ?? expression.Type;
        if (source == typeof(int))
        {
            return target == typeof(long) ? "bigint" :
                target == typeof(double) ? "float" :
                target == typeof(decimal) ? "decimal(10, 0)" : null;
        }

        return source == typeof(long)
            ? target == typeof(double) ? "float" : target == typeof(decimal) ? "decimal(19, 0)" : null
            : null;
    }

    internal static object? Evaluate(Expression expression)
    {
        if (expression is ConstantExpression constant)
        {
            return constant.Value;
        }

        if (expression is MemberExpression member &&
            member.Member is FieldInfo field &&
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

internal sealed record SqlServerTranslation(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

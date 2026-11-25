using System.Text;

namespace RepoStack.PostgreSQL;

internal static class PostgreSqlNaming
{
    public static string ToSnakeCase(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var result = new StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsUpper(character))
            {
                if (index > 0 &&
                    (char.IsLower(value[index - 1]) ||
                    (index + 1 < value.Length && char.IsLower(value[index + 1]))))
                {
                    result.Append('_');
                }

                result.Append(char.ToLowerInvariant(character));
            }
            else
            {
                result.Append(character);
            }
        }

        return result.ToString();
    }

    public static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return '"' + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }
}

using System.Reflection;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Configures convention-based PostgreSQL mapping and repository transactions.
/// </summary>
public sealed class PostgreSqlOptions
{
    /// <summary>
    /// Gets or sets whether repositories start a transaction before their first write.
    /// </summary>
    public bool StartTransactionsBeforeAnyModification { get; set; }

    /// <summary>Allow custom ApplyQuery implementations to materialize the entire table.</summary>
    public bool AllowClientSideEvaluation { get; set; }

    /// <summary>
    /// Gets or sets the table-name resolver. The default converts the CLR type name to snake case.
    /// </summary>
    public Func<Type, string> TableNameResolver { get; set; } = static type =>
        PostgreSqlNaming.ToSnakeCase(type.Name);

    /// <summary>
    /// Gets or sets the schema-name resolver. The default schema is the PostgreSQL public schema.
    /// </summary>
    public Func<Type, string?> SchemaNameResolver { get; set; } = static _ => "public";

    /// <summary>
    /// Gets or sets the column-name resolver. The default converts property names to snake case.
    /// </summary>
    public Func<PropertyInfo, string> ColumnNameResolver { get; set; } = DefaultColumnName;

    internal static readonly Func<PropertyInfo, string> DefaultColumnName = static property =>
        PostgreSqlNaming.ToSnakeCase(property.Name);
}

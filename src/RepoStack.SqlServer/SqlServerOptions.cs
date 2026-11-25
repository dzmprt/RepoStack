using System.Reflection;

namespace RepoStack.SqlServer;

/// <summary>
/// Configures convention-based SQL Server mapping and repository transactions.
/// </summary>
public sealed class SqlServerOptions
{
    public bool StartTransactionsBeforeAnyModification { get; set; }

    public Func<Type, string> TableNameResolver { get; set; } = static type => type.Name;

    public Func<Type, string?> SchemaNameResolver { get; set; } = static _ => "dbo";

    public Func<PropertyInfo, string> ColumnNameResolver { get; set; } = static property => property.Name;
}

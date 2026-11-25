namespace RepoStack.MongoDB;

/// <summary>
/// Configures MongoDB collection mapping and repository transactions.
/// </summary>
public sealed class MongoDBOptions
{
    /// <summary>
    /// Gets or sets whether repositories start a transaction before their first write.
    /// </summary>
    public bool StartTransactionsBeforeAnyModification { get; set; }

    /// <summary>
    /// Gets or sets the collection-name resolver. The default uses the CLR type name.
    /// </summary>
    public Func<Type, string> CollectionNameResolver { get; set; } = static type => type.Name;
}

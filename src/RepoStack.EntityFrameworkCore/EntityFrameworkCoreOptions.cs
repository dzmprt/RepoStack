namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Configures Entity Framework Core repository behavior.
/// </summary>
public sealed class EntityFrameworkCoreOptions
{
    /// <summary>
    /// Gets or sets whether repositories start a transaction before their first write.
    /// </summary>
    public bool StartTransactionsBeforeAnyModification { get; set; }
}

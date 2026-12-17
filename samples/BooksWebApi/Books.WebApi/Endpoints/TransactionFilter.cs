using RepoStack;

namespace Books.WebApi.Endpoints;

/// <summary>
/// Completes the transaction started by a write before the endpoint sends its response.
/// </summary>
internal sealed class TransactionFilter : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var transaction = context.HttpContext.RequestServices.GetRequiredService<ITransactionManager>();
        try
        {
            var result = await next(context);
            if (transaction.IsTransactionStarted)
            {
                await transaction.CommitTransactionIfExistsAsync(context.HttpContext.RequestAborted);
            }
            return result;
        }
        catch
        {
            await transaction.RollbackTransactionIfExistsAsync();
            throw;
        }
    }
}

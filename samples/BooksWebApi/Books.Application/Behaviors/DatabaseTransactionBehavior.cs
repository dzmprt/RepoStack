
using MitMediator;
using RepoStack;

namespace Books.Application.Behaviors;

public class DatabaseTransactionBehavior<TRequest, TResponse>(ITransactionManager transactionManager) :
    IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async ValueTask<TResponse> HandleAsync(
        TRequest request,
        IRequestHandlerNext<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (transactionManager.IsTransactionStarted)
        {
            return await next.InvokeAsync(request, cancellationToken);
        }

        try
        {
            var result = await next.InvokeAsync(request, cancellationToken);
            await transactionManager.CommitTransactionIfExistsAsync(cancellationToken);
            return result;
        }
        catch (Exception)
        {
            await transactionManager.RollbackTransactionIfExistsAsync();
            throw;
        }
    }
}
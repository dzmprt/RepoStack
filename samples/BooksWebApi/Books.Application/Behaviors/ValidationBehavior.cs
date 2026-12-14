using FluentValidation;
using FluentValidation.Results;
using MitMediator;

namespace Books.Application.Behaviors;

/// <summary>
/// Request validation pipeline behavior. 
/// </summary>
/// <typeparam name="TRequest">Request type.</typeparam>
/// <typeparam name="TResponse">Response type.</typeparam>
internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    /// <inheritdoc/>
    /// <returns>The response from the next handler in the pipeline.</returns>
    public async ValueTask<TResponse> HandleAsync(TRequest request, IRequestHandlerNext<TRequest, TResponse> next, CancellationToken cancellationToken)
    {
        var failures = new List<ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors);
        }

        if (failures.Count != 0) throw new ValidationException(failures);

        return await next.InvokeAsync(request, cancellationToken);    
    }
}
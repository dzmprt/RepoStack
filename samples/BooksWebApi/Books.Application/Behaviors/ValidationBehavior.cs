using FluentValidation;
using MitMediator;

namespace Books.Application.Behaviors;

/// <summary>
/// Request validation pipeline behavior.
/// </summary>
/// <typeparam name="TRequest">
/// Request type.
/// </typeparam>
/// <typeparam name="TResponse">
/// Response type.
/// </typeparam>
internal class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    /// <summary>
    /// Creates a validation step for the current request type.
    /// </summary>
    /// <param name="validators">
    /// The registered validators, executed in registration order.
    /// </param>
    public ValidationBehavior(IEnumerable<IValidator<TRequest>> validators)
    {
        _validators = validators;
    }

    /// <summary>
    /// Runs all validators and forwards the request only if validation succeeds.
    /// </summary>
    /// <param name="request">
    /// The request to validate.
    /// </param>
    /// <param name="next">
    /// The next pipeline step.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The response from the next step.
    /// </returns>
    public async ValueTask<TResponse> HandleAsync(TRequest request, IRequestHandlerNext<TRequest, TResponse> next, CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in _validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors);
        }
        if (failures.Count != 0)
        {
            throw new ValidationException(failures);
        }

        return await next.InvokeAsync(request, cancellationToken);
    }
}

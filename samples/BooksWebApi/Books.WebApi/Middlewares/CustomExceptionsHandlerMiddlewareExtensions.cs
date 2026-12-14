using Books.Application.Exceptions;
using FluentValidation;

namespace Books.WebApi.Middlewares;

/// <summary>
/// Custom exceptions handler middleware.
/// </summary>
internal class CustomExceptionsHandlerMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of <see cref="CustomExceptionsHandlerMiddleware"/>.
    /// </summary>
    /// <param name="next">Next delegate.</param>
    public CustomExceptionsHandlerMiddleware(RequestDelegate next)
    {
        _next = next;
    }


    /// <summary>
    /// Invoke handler.
    /// </summary>
    /// <param name="context"><see cref="HttpContext"/>.</param>
    /// <param name="logger"><see cref="ILogger"/></param>
    public async Task Invoke(HttpContext context, ILogger<CustomExceptionsHandlerMiddleware> logger)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            if (!await HandleExceptionAsync(context, exception, logger))
            {
                throw;
            }
        }
    }

    private static async Task<bool> HandleExceptionAsync(HttpContext context, Exception exception, ILogger<CustomExceptionsHandlerMiddleware> logger)
    {
        var status = exception switch
        {
            ValidationException or BadOperationException => StatusCodes.Status400BadRequest,
            NotFoundException => StatusCodes.Status404NotFound,
            ForbiddenException => StatusCodes.Status403Forbidden,
            _ => 0
        };
        if (status == 0 || context.Response.HasStarted)
        {
            return false;
        }

        logger.LogWarning(exception, "Request failed with status {Status}", status);
        var result = exception is ValidationException validation
            ? Results.ValidationProblem(validation.Errors.GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            : Results.Problem(statusCode: status, detail: exception.Message);
        await result.ExecuteAsync(context);
        return true;
    }
}

/// <summary>
/// Custom exceptions handler middleware extensions.
/// </summary>
internal static class CustomExceptionsHandlerMiddlewareExtensions
{
    /// <summary>
    /// Use custom exceptions handler.
    /// </summary>
    /// <param name="builder"><see cref="IApplicationBuilder"/>.</param>
    /// <returns><see cref="IApplicationBuilder"/>.</returns>
    public static IApplicationBuilder UseCustomExceptionsHandler(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<CustomExceptionsHandlerMiddleware>();
    }
}
using FluentValidation;
using JwtAuth.Application.Exceptions;
using JwtAuth.Domain.Game;
using Microsoft.AspNetCore.Mvc;

namespace JwtAuth.API.Middleware;

public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted)
            {
                throw;
            }

            var (statusCode, title, detail, errors) = exception switch
            {
                ValidationException validationException => (
                    StatusCodes.Status400BadRequest,
                    "Validation failed",
                    "One or more validation errors occurred.",
                    validationException.Errors
                        .GroupBy(error => error.PropertyName)
                        .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).Distinct().ToArray())),
                AuthException authException => (
                    authException.StatusCode,
                    "Request failed",
                    authException.Message,
                    (IDictionary<string, string[]>?)null),
                GameRuleException gameException => (
                    GameStatusCode(gameException.Code),
                    "Game request rejected",
                    gameException.Message,
                    (IDictionary<string, string[]>?)null),
                _ => (
                    StatusCodes.Status500InternalServerError,
                    "An unexpected error occurred",
                    "The server could not complete the request.",
                    (IDictionary<string, string[]>?)null)
            };

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                logger.LogError(exception, "Unhandled exception for request {TraceId}", context.TraceIdentifier);
            }

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Extensions =
                {
                    ["errors"] = errors,
                    ["traceId"] = context.TraceIdentifier
                }
            });
        }
    }

    private static int GameStatusCode(string code) => code switch
    {
        "room_not_found" => StatusCodes.Status404NotFound,
        "not_room_member" => StatusCodes.Status403Forbidden,
        "already_in_room" or "room_full" or "game_already_started" or "wrong_phase" or "host_only" or
            "action_already_submitted" or "repeated_protection" => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };
}

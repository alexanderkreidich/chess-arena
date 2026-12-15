using Chess.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Chess.Server;

/// <summary>Отказ с кодом HTTP и объяснением для игрока.</summary>
public sealed class ApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;

    /// <summary>Единственное место, где ошибки превращаются в ответы (Problem Details, RFC 9457).</summary>
    public static ProblemHttpResult ToResponse(HttpContext context)
    {
        var (status, message) = context.Features.Get<IExceptionHandlerFeature>()?.Error switch
        {
            ApiException e => (e.Status, e.Message),
            ChessException e => (StatusCodes.Status400BadRequest, e.Message),
            BadHttpRequestException e => (e.StatusCode, "Запрос не разобран: проверьте JSON и параметры."),
            _ => (StatusCodes.Status500InternalServerError, "Внутренняя ошибка сервера."),
        };
        return TypedResults.Problem(statusCode: status, detail: message);
    }
}

using Messenger.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Infrastructure;

public static class ErrorMapping
{
    public static ActionResult ToActionResult(this Error error)
    {
        var status = error.Code switch
        {
            ErrorCode.Validation => StatusCodes.Status400BadRequest,
            ErrorCode.InvalidCredentials => StatusCodes.Status401Unauthorized,
            ErrorCode.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorCode.Forbidden => StatusCodes.Status403Forbidden,
            ErrorCode.NotFound => StatusCodes.Status404NotFound,
            ErrorCode.Conflict => StatusCodes.Status409Conflict,
            ErrorCode.LockedOut => StatusCodes.Status423Locked,
            ErrorCode.EmailNotConfirmed => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest,
        };

        var problem = new ProblemDetails
        {
            Status = status,
            Title = error.Message,
        };
        problem.Extensions["code"] = error.Code.ToString();
        if (error.Details is not null)
        {
            problem.Extensions["errors"] = error.Details;
        }

        return new ObjectResult(problem) { StatusCode = status };
    }
}

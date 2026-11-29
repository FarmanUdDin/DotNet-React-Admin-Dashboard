using AdminFlow.Application.Common.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AdminFlow.API.Common;

/// <summary>
/// Maps application <see cref="Error"/>s to RFC 9457 ProblemDetails responses, with a
/// stable machine-readable <c>code</c> extension.
/// </summary>
internal static class ProblemResults
{
    public static ObjectResult ToProblem(this ControllerBase controller, Error error)
    {
        var factory = controller.ProblemDetailsFactory;
        var httpContext = controller.HttpContext;

        if (error is { Type: ErrorType.Validation, ValidationErrors: not null })
        {
            var modelState = new ModelStateDictionary();
            foreach (var (field, messages) in error.ValidationErrors)
            {
                foreach (var message in messages)
                {
                    modelState.AddModelError(field, message);
                }
            }

            var validation = factory.CreateValidationProblemDetails(
                httpContext, modelState, StatusCodes.Status400BadRequest, title: error.Message);
            validation.Extensions["code"] = error.Code;

            return new ObjectResult(validation) { StatusCode = StatusCodes.Status400BadRequest };
        }

        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        var problem = factory.CreateProblemDetails(httpContext, status, title: error.Message);
        problem.Extensions["code"] = error.Code;

        return new ObjectResult(problem) { StatusCode = status };
    }
}

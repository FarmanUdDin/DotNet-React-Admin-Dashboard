using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace AdminFlow.API.Authentication;

/// <summary>
/// Documents the required CSRF header on cookie-authenticated endpoints, so they can be
/// called from Swagger UI.
/// </summary>
internal sealed class CsrfHeaderOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var requiresHeader = context.MethodInfo
            .GetCustomAttributes(inherit: true)
            .OfType<RequireCsrfHeaderAttribute>()
            .Any();

        if (!requiresHeader)
        {
            return;
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = RequireCsrfHeaderAttribute.HeaderName,
            In = ParameterLocation.Header,
            Required = true,
            Description = "CSRF protection. Must be 'XMLHttpRequest'.",
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Default = JsonValue.Create(RequireCsrfHeaderAttribute.HeaderValue)
            }
        });
    }
}

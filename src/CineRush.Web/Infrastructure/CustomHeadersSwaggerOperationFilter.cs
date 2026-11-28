using CineRush.Application.Bookings.DTOs;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace CineRush.Web.Infrastructure;

public sealed class CustomHeadersSwaggerOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        operation.Parameters ??= new List<OpenApiParameter>();

        var idempotentAttr = context.MethodInfo
            .GetCustomAttributes(typeof(IdempotentAttribute), inherit: true)
            .OfType<IdempotentAttribute>()
            .FirstOrDefault();

        if (idempotentAttr is not null)
        {
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = IdempotencyActionFilter.HeaderName,
                In = ParameterLocation.Header,
                Required = idempotentAttr.Required,
                Description = "Unique client-generated key (e.g. UUID) to safely retry without duplicate orders/payments.",
                Schema = new OpenApiSchema { Type = "string", Example = new OpenApiString(Guid.NewGuid().ToString()) }
            });
        }

        if (string.Equals(context.MethodInfo.Name, "HoldSeats", StringComparison.Ordinal))
        {
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-Lock-Strategy",
                In = ParameterLocation.Header,
                Required = false,
                Description = "Optional double-booking lock strategy override for benchmarking.",
                Schema = new OpenApiSchema
                {
                    Type = "string",
                    Enum = Enum.GetNames<SeatLockStrategy>()
                        .Select(n => (IOpenApiAny)new OpenApiString(n))
                        .ToList()
                }
            });
        }
    }
}

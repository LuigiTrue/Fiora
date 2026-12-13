using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Fiora.Api;

public sealed class ApiOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAuthorizeData>().Any())
        {
            operation.Responses.TryAdd("401", new() { Description = "Sessão ausente ou inválida" });
            operation.Responses.TryAdd("403", new() { Description = "Perfil sem permissão" });
            operation.Security = [new() { [new() { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Identity" } }] = [] }];
        }
        if (context.ApiDescription.HttpMethod == "POST")
        {
            operation.Parameters.Add(new() { Name = "X-CSRF-TOKEN", In = ParameterLocation.Header, Required = true,
                Description = "Token obtido em GET /api/auth/csrf com o mesmo cookie.", Schema = new() { Type = "string" } });
            operation.Responses.TryAdd("400", new() { Description = "Entrada inválida ou validação CSRF recusada" });
        }
    }
}

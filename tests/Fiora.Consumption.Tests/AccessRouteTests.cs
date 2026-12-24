using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Fiora.Api;
using Fiora.Domain.Entities;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Toda rota da API pede uma permissão no servidor: sem sessão, 401; com sessão e sem a permissão, 403.</summary>
public sealed class AccessRouteTests
{
    /// <summary>Rotas da própria sessão: entrar, sair, saber quem é e trocar a senha.</summary>
    private static readonly string[] OwnSession = ["Csrf", "Login", "Me", "ChangePassword", "Logout"];

    private static IEnumerable<(string Method, string Path, ControllerActionDescriptor Action)> Routes(IServiceProvider services) =>
        from endpoint in services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
        let action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()
        where action != null
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"]
        select (method, "/" + Regex.Replace(endpoint.RoutePattern.RawText!, @"\{(\w+)(:\w+)?\}", m => m.Groups[2].Value switch
        {
            ":int" => "1", ":guid" => Guid.Empty.ToString(), _ => m.Groups[1].Value == "estoque" ? "997" : m.Groups[1].Value == "kind" ? "Estoque" : "x",
        }), action);

    [Fact]
    public void EveryActionDeclaresWhoCanUseIt()
    {
        var open = typeof(Program).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => (Type: t, Method: m)))
            .Where(a => a.Method.GetCustomAttributes().Any(x => x is Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute))
            .Where(a => !a.Method.GetCustomAttributes().Concat(a.Type.GetCustomAttributes()).Any(x => x is RequiresAttribute or AdminOnlyAttribute))
            .Select(a => $"{a.Type.Name}.{a.Method.Name}").Order();
        Assert.Equal(OwnSession.Select(n => "AuthController." + n).Order(), open);
    }

    [Fact]
    public async Task NoRouteAnswersWithoutSessionOrWithoutPermission()
    {
        using var app = new ApiTestApp();
        using var visitor = ApiTestApp.Browser(app);
        await ApiTestApp.UserAsync(app, "novo");
        // Usuário sem nenhuma permissão, e outro com todas as de consulta: o segundo não altera nada nem entra no que é do administrador.
        using var newcomer = await ApiTestApp.SignInAsync(app, "novo");
        var reader = await ApiTestApp.UserAsync(app, "leitor");
        await ApiTestApp.FeaturesAsync(app, reader.Id, Enum.GetValues<Feature>().Where(f => f.ToString().EndsWith("View")).ToArray());
        using var viewer = await ApiTestApp.SignInAsync(app, "leitor");
        var routes = Routes(app.Services).Where(r => r.Action.ControllerName != "Auth").DistinctBy(r => (r.Method, r.Path)).ToArray();
        Assert.True(routes.Length > 100, $"{routes.Length} rotas");
        var wrong = new List<string>();
        foreach (var (method, path, action) in routes)
        {
            async Task Expect(HttpClient client, HttpStatusCode expected, string who)
            {
                var request = new HttpRequestMessage(new(method), path);
                if (method == "POST")
                    request.Content = action.MethodInfo.GetCustomAttribute<ConsumesAttribute>() != null
                        ? new MultipartFormDataContent { { new StringContent("x"), "x" } } : new StringContent("{}", Encoding.UTF8, "application/json");
                var response = await client.SendAsync(request);
                if (response.StatusCode != expected) wrong.Add($"{who}: {method} {path} → {(int)response.StatusCode}");
            }
            await Expect(visitor, HttpStatusCode.Unauthorized, "sem sessão");
            await Expect(newcomer, HttpStatusCode.Forbidden, "sem permissão");
            var needs = action.EndpointMetadata.OfType<RequiresAttribute>().ToArray();
            if (action.EndpointMetadata.OfType<AdminOnlyAttribute>().Any() || needs.Any(n => n.Any.All(f => !f.ToString().EndsWith("View"))) ||
                action.EndpointMetadata.OfType<CompleteAccessAttribute>().Any())
                await Expect(viewer, HttpStatusCode.Forbidden, "só consulta");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}

using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Fiora.Consumption.Tests;

// O MVC recusa em tempo de execução (erro 500) records de entrada com validação em [property: ...]
// quando a propriedade vem do construtor primário. A validação precisa ficar no parâmetro.
public class ActionContractTests
{
    [Fact]
    public void InputRecordsKeepValidationOnConstructorParameters()
    {
        var actions = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly));
        var problems = new List<string>();
        var seen = new HashSet<Type>();
        foreach (var parameter in actions.SelectMany(a => a.GetParameters()))
            Check(parameter.ParameterType, seen, problems);
        Assert.Empty(problems);
    }

    private static void Check(Type type, HashSet<Type> seen, List<string> problems)
    {
        type = Nullable.GetUnderlyingType(type) ?? (type.IsArray ? type.GetElementType()! : type);
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type.Namespace?.StartsWith("System") == true
            || type.Namespace?.StartsWith("Microsoft") == true || !seen.Add(type)) return;
        var constructorNames = type.GetConstructors()
            .SelectMany(c => c.GetParameters()).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (constructorNames.Contains(property.Name) && property.GetCustomAttributes<ValidationAttribute>().Any())
                problems.Add($"{type.Name}.{property.Name}");
            Check(property.PropertyType, seen, problems);
        }
    }
}

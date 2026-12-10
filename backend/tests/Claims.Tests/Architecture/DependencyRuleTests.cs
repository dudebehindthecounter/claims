using System.Reflection;
using Claims.Domain;

namespace Claims.Tests.Architecture;

public class DependencyRuleTests
{
    private static readonly string[] Forbidden =
        ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Azure", "Claims.Api"];

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static bool IsForbidden(string? ns) =>
        ns is not null && Forbidden.Any(f => ns.StartsWith(f, StringComparison.Ordinal));

    private static IEnumerable<Type> Unwrap(Type t)
    {
        yield return t;
        if (t.HasElementType) foreach (var e in Unwrap(t.GetElementType()!)) yield return e;
        if (t.IsGenericType) foreach (var a in t.GetGenericArguments()) foreach (var e in Unwrap(a)) yield return e;
    }

    [Fact]
    public void Domain_has_no_dependency_on_infrastructure_or_api()
    {
        var referenced = typeof(Claim).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!).Where(n => IsForbidden(n)).ToList();
        Assert.Empty(referenced);
    }

    [Fact]
    public void Domain_types_do_not_use_infrastructure_namespaces()
    {
        var offenders = new List<string>();
        foreach (var type in typeof(Claim).Assembly.GetTypes())
        {
            void Check(Type used, string where)
            {
                if (Unwrap(used).Any(u => IsForbidden(u.Namespace))) offenders.Add($"{type.FullName}: {where}");
            }
            foreach (var f in type.GetFields(All)) Check(f.FieldType, $"field {f.Name}");
            foreach (var p in type.GetProperties(All)) Check(p.PropertyType, $"property {p.Name}");
            foreach (var c in type.GetConstructors(All))
                foreach (var p in c.GetParameters()) Check(p.ParameterType, $"ctor parameter {p.Name}");
            foreach (var m in type.GetMethods(All))
                foreach (var p in m.GetParameters()) Check(p.ParameterType, $"method {m.Name} parameter {p.Name}");
        }
        Assert.Empty(offenders);
    }
}

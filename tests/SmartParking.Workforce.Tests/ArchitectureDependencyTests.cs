using System.Reflection;
using NetArchTest.Rules;

namespace SmartParking.Workforce.Tests;

/// <summary>
/// Enforces Clean Architecture layer dependency boundaries for the Workforce microservice.
/// </summary>
public class ArchitectureDependencyTests
{
    private const string Service = "SmartParking.Workforce";
    private static readonly Assembly DomainAssembly = Assembly.Load($"{Service}.Domain");
    private static readonly Assembly ApplicationAssembly = Assembly.Load($"{Service}.Application");
    private static readonly Assembly InfrastructureAssembly = Assembly.Load($"{Service}.Infrastructure");
    private static readonly Assembly PersistenceAssembly = Assembly.Load($"{Service}.Persistence");
    private static readonly Assembly ApiAssembly = Assembly.Load($"{Service}.API");

    /// <summary>
    /// Verifies that Domain does not depend on outer layers or EF Core.
    /// </summary>
    [Fact]
    public void Domain_Should_Not_Depend_On_Outer_Layers_Or_EfCore()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                $"{Service}.Application",
                $"{Service}.Infrastructure",
                $"{Service}.Persistence",
                $"{Service}.API",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>
    /// Verifies that Application does not depend on outer layers or EF Core.
    /// </summary>
    [Fact]
    public void Application_Should_Not_Depend_On_Outer_Layers_Or_EfCore()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                $"{Service}.Infrastructure",
                $"{Service}.Persistence",
                $"{Service}.API",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>
    /// Verifies that Infrastructure does not depend on Persistence, API, or EF Core.
    /// </summary>
    [Fact]
    public void Infrastructure_Should_Not_Depend_On_Persistence_Or_Api()
    {
        var referenced = InfrastructureAssembly.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
        Assert.DoesNotContain($"{Service}.Persistence", referenced);
        Assert.DoesNotContain($"{Service}.API", referenced);

        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOnAny($"{Service}.Persistence", $"{Service}.API", "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>
    /// Verifies that Persistence does not depend on Infrastructure or API.
    /// </summary>
    [Fact]
    public void Persistence_Should_Not_Depend_On_Infrastructure_Or_Api()
    {
        var referenced = PersistenceAssembly.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
        Assert.DoesNotContain($"{Service}.Infrastructure", referenced);
        Assert.DoesNotContain($"{Service}.API", referenced);
    }

    /// <summary>
    /// Verifies that API Controllers do not depend on Infrastructure, Persistence, or EF Core.
    /// </summary>
    [Fact]
    public void Controllers_Should_Not_Depend_On_Infrastructure_Persistence_Or_EfCore()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That().ResideInNamespace($"{Service}.API.Controllers")
            .ShouldNot()
            .HaveDependencyOnAny(
                $"{Service}.Infrastructure",
                $"{Service}.Persistence",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static string Describe(TestResult result) =>
        "Architecture violation: " + string.Join(", ", result.FailingTypeNames ?? []);
}

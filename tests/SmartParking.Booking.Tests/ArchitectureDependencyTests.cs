using System.Reflection;
using NetArchTest.Rules;

namespace SmartParking.Booking.Tests;

public class ArchitectureDependencyTests
{
    private const string Service = "SmartParking.Booking";
    private static readonly Assembly DomainAssembly = Assembly.Load($"{Service}.Domain");
    private static readonly Assembly ApplicationAssembly = Assembly.Load($"{Service}.Application");
    private static readonly Assembly InfrastructureAssembly = Assembly.Load($"{Service}.Infrastructure");
    private static readonly Assembly PersistenceAssembly = Assembly.Load($"{Service}.Persistence");
    private static readonly Assembly ApiAssembly = Assembly.Load($"{Service}.API");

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

    [Fact]
    public void Persistence_Should_Not_Depend_On_Infrastructure_Or_Api()
    {
        var referenced = PersistenceAssembly.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
        Assert.DoesNotContain($"{Service}.Infrastructure", referenced);
        Assert.DoesNotContain($"{Service}.API", referenced);
    }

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

    /// <summary>
    /// The shared pricing project depends only on the base class library (no MediatR, gRPC or EF).
    /// </summary>
    [Fact]
    public void SharedPricing_Should_Depend_Only_On_The_Bcl()
    {
        var referenced = typeof(SmartParking.Shared.Pricing.SegmentedFeeCalculator).Assembly
            .GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        Assert.All(referenced, n => Assert.True(
            n.StartsWith("System", StringComparison.Ordinal) || n == "netstandard" || n == "mscorlib",
            $"Unexpected reference: {n}"));
    }

    private static string Describe(TestResult result) =>
        "Architecture violation: " + string.Join(", ", result.FailingTypeNames ?? []);
}

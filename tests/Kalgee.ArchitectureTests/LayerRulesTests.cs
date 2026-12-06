using System.Reflection;

using NetArchTest.Rules;

namespace Kalgee.ArchitectureTests;

/// <summary>BE-T-001: layer rules of SD-100 and the "no CQRS, no mediator" decision of SD-101.</summary>
public class LayerRulesTests
{
    private static readonly Assembly Domain = typeof(Kalgee.Domain.Common.Entity).Assembly;
    private static readonly Assembly Application = typeof(Kalgee.Application.Common.IClock).Assembly;
    private static readonly Assembly Infrastructure = typeof(Kalgee.Infrastructure.SystemClock).Assembly;
    private static readonly Assembly Api = typeof(Kalgee.Api.Endpoints.V1RouteGroup).Assembly;

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void Domain_Dependencies_AreBaseClassLibraryOnly()
    {
        var referenced = Domain.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.All(referenced, name => Assert.True(
            name is "System.Runtime" or "System.Collections" or "System.Linq" or "netstandard" or "mscorlib" || name.StartsWith("System.", StringComparison.Ordinal),
            $"Domain references {name}, which is not part of the base class library."));
        Assert.DoesNotContain(referenced, n => n.StartsWith("Microsoft.", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void Domain_Types_DoNotDependOnOtherLayersOrFrameworks()
    {
        var result = Types.InAssembly(Domain).ShouldNot().HaveDependencyOnAny(
            "Kalgee.Application", "Kalgee.Infrastructure", "Kalgee.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Serilog", "FluentValidation").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void Application_Types_DoNotDependOnInfrastructureOrApi()
    {
        var result = Types.InAssembly(Application).ShouldNot().HaveDependencyOnAny("Kalgee.Infrastructure", "Kalgee.Api").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void Infrastructure_Types_DoNotDependOnApi()
    {
        var result = Types.InAssembly(Infrastructure).ShouldNot().HaveDependencyOn("Kalgee.Api").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void AllLayers_NoMediatorOrCqrsHandlerTypes()
    {
        foreach (var assembly in new[] { Domain, Application, Infrastructure, Api })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a => a.Name!.Contains("MediatR", StringComparison.OrdinalIgnoreCase));

            var handlers = Types.InAssembly(assembly).That().HaveNameEndingWith("CommandHandler", StringComparison.Ordinal)
                .Or().HaveNameEndingWith("QueryHandler", StringComparison.Ordinal)
                .GetTypes();
            Assert.Empty(handlers);
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-001")]
    public void Endpoints_DoNotUseDbContext()
    {
        var result = Types.InAssembly(Api).That().ResideInNamespace("Kalgee.Api.Endpoints")
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    [Trait("Batch", "WB-1.3.3")]
    [Trait("Scenario", "BE-T-001")]
    public void SpreadsheetLibraries_AreUsedByInfrastructureOnly()
    {
        foreach (var assembly in new[] { Domain, Application, Api })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a => a.Name is "ClosedXML" or "CsvHelper" or "DocumentFormat.OpenXml");
        }
    }

    private static string Describe(TestResult result) =>
        "Violations: " + string.Join(", ", result.FailingTypeNames ?? []);

}

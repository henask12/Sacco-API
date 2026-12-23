using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Sacco.Architecture.Tests;

/// <summary>Layer rules from docs/04 §3: Api → Application → Domain; Infrastructure implements Application.</summary>
public class LayerRules
{
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(Domain.AssemblyMarker).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(Application.AssemblyMarker).Assembly;
    private static readonly System.Reflection.Assembly IamValidationAssembly = typeof(Iam.Validation.AssemblyMarker).Assembly;

    private static readonly ArchUnitNET.Domain.Architecture Architecture = new ArchLoader()
        .LoadAssemblies(
            DomainAssembly,
            ApplicationAssembly,
            typeof(Infrastructure.AssemblyMarker).Assembly,
            IamValidationAssembly,
            typeof(Api.AssemblyMarker).Assembly)
        .Build();

    private static ArchUnitNET.Fluent.Syntax.Elements.Types.GivenTypesConjunction InNamespaces(params string[] prefixes) =>
        Types().That().ResideInNamespaceMatching($"^({string.Join('|', prefixes.Select(System.Text.RegularExpressions.Regex.Escape))})(\\..*)?$");

    [Fact]
    public void domain_depends_on_nothing_but_the_base_library() =>
        Types().That().ResideInAssembly(DomainAssembly).Should()
            .NotDependOnAny(InNamespaces("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "Sacco.Application", "Sacco.Infrastructure", "Sacco.Api"))
            .Check(Architecture);

    [Fact]
    public void application_does_not_depend_on_infrastructure_or_frameworks() =>
        Types().That().ResideInAssembly(ApplicationAssembly).Should()
            .NotDependOnAny(InNamespaces("Sacco.Infrastructure", "Sacco.Api", "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore"))
            .Check(Architecture);

    [Fact]
    public void iam_validation_does_not_depend_on_infrastructure() =>
        Types().That().ResideInAssembly(IamValidationAssembly).Should()
            .NotDependOnAny(InNamespaces("Sacco.Infrastructure", "Microsoft.EntityFrameworkCore"))
            .Check(Architecture);
}

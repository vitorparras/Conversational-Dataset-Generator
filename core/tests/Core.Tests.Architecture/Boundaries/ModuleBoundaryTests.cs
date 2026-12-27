using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>Modules meet through contracts and the platform, as docs/arquitetura/002-fronteiras.md describes, with the host as the one composition root.</summary>
public sealed class ModuleBoundaryTests
{
    private static readonly Lazy<IReadOnlyList<CompilerInvocation>> Production = new(() => ModuleGraph.Invocations(SourceTree.ProductionProjects()));

    public static TheoryData<string, string> AllowedReferences() => new()
    {
        { "Core.Boundary", "Core.Boundary.Contracts" },
        { "Core.Boundary", "Core.Platform" },
        { "Core.Persistence", "Core.Boundary.Contracts" },
        { "Core.Boundary.Contracts", "Core.Platform" },
        { "Core.Boundary.Contracts", "Core.Persistence.Contracts" },
        { "Core.Host", "Core.Boundary" },
        { "Core.Host", "Core.Boundary.Contracts" },
        { "Core.Host", "Core.Platform" },
        { "Core.Export", "Core.Agreement" },
    };

    public static TheoryData<string, string> RefusedReferences() => new()
    {
        { "Core.Boundary", "Core.Host" },
        { "Core.Platform", "Core.Boundary" },
        { "Core.Platform", "Core.Boundary.Contracts" },
        { "Core.Platform", "Core.Host" },
        { "Core.Persistence", "Core.Boundary" },
        { "Core.Boundary.Contracts", "Core.Boundary" },
        { "Core.Persistence", "Core.Contracts" },
        { "Core.Persistence", "Core.Boundary.Contracts.Http" },
        { "Core.Persistence", "Core.BoundaryContracts" },
        { "Core.Agreement", "Core.Export" },
    };

    /// <summary>Every production module but the host paired with the agreement, and the export paired with every other one.</summary>
    public static TheoryData<string, string> ReferencesAroundTheExportAndTheAgreement()
    {
        var modules = SourceTree.ProductionProjects().Select(project => project.ModuleName)
            .Where(module => module is not ("Core.Export" or "Core.Agreement" or ModuleBoundaryRules.Platform) && !module.EndsWith(".Contracts", StringComparison.Ordinal)).ToList();
        return
        [
            .. modules.Where(module => module != ModuleBoundaryRules.Host).Append(ModuleBoundaryRules.Platform).Select(module => (module, "Core.Agreement")),
            .. modules.Select(module => ("Core.Export", module)),
        ];
    }

    [Fact]
    public void ProductionModulesReferenceOnlyContractsAndThePlatform()
    {
        var refused = ModuleBoundaryRules.Refused(Production.Value.SelectMany(ModuleGraph.Of));

        Assert.Empty(refused);
    }

    [Fact]
    public void ProductionAssembliesCarryTheirProjectNames()
    {
        var renamed = ModuleBoundaryRules.Renamed(Production.Value);

        Assert.Empty(renamed);
    }

    [Fact]
    public void ProductionGraphIsReadFromTheCompiledReferences()
    {
        var references = Production.Value.SelectMany(ModuleGraph.Of);

        Assert.Contains(new ModuleReference(ModuleBoundaryRules.Host, ModuleBoundaryRules.Platform), references);
    }

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void ReferenceToContractsOrThePlatformOrFromTheHostIsAccepted(string from, string to)
    {
        var refused = ModuleBoundaryRules.Refused([new ModuleReference(from, to)]);

        Assert.Empty(refused);
    }

    [Theory]
    [MemberData(nameof(RefusedReferences))]
    [MemberData(nameof(ReferencesAroundTheExportAndTheAgreement))]
    public void ReferenceToAModuleOrFromThePlatformIsRefused(string from, string to)
    {
        var reference = new ModuleReference(from, to);

        var refused = ModuleBoundaryRules.Refused([reference]);

        Assert.Equal([reference], refused);
    }
}

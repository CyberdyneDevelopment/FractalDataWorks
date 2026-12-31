using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records.Abstractions.Tests;

/// <summary>
/// Tests for the widened definitions (FDW-9034): the kinds of principal and of workflow point are type collections, the same scope rule
/// that picks a document type picks a document type detail or a workflow, and each read command checks itself before it is sent.
/// </summary>
public sealed class WorkflowDefinitionTests
{
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");

    private sealed record Workflow(string Code, string Name, Guid? TenantId = null, Guid? OrganizationId = null, bool Locked = false) : IWorkflowDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();
        public string? Description => null;
    }

    private sealed record TypeDefinition(string Code, string Name, Guid? TenantId = null, Guid? OrganizationId = null) : IDocumentTypeDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();
        public bool Locked => false;
        public string? Description => null;
        public string? Workflow => "Lease flow";
        public IReadOnlyList<IDocumentTypeAttribute> Attributes => [];
        public IDefinitionPrincipal? Custodian => null;
        public string? Classification => null;
        public int? HideAfterRecordedDays => 30;
        public int? PurgeAfterHiddenDays => 365;
        public IReadOnlyList<IDocumentTypeCopyRule> CopyRules => [];
        public string? SettingsJson => null;
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData("Person")]
    [InlineData("Role")]
    [InlineData("Address")]
    public void APrincipalKindIsFoundByName(string name) =>
        PrincipalKinds.ByName(name).Name.ShouldBe(name);

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData("Mark")]
    [InlineData("Stage")]
    public void AWorkflowPointKindIsFoundByName(string name) =>
        WorkflowPointKinds.ByName(name).Name.ShouldBe(name);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void AKindNoCollectionDeclaresIsTheSentinelNotAnotherKind()
    {
        PrincipalKinds.ByName("Group").ShouldBeSameAs(PrincipalKinds.NotFound);
        WorkflowPointKinds.ByName("Mark and Stage").ShouldBeSameAs(WorkflowPointKinds.NotFound);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheScopeRulePicksTheOrganizationsWorkflowOverTheTenants()
    {
        var rows = new[] { new Workflow("Lease flow", "Tenant lease flow", Rayburn), new Workflow("lease flow", "Finance lease flow", Rayburn, Finance) };

        var effective = ScopedDefinitions.Effective<Workflow>(rows, Rayburn, Finance, "Lease flow", NullLogger.Instance);

        effective.HasSucceeded(out var picked).ShouldBeTrue(effective.CurrentMessage);
        picked.ShouldNotBeNull().Definition.Name.ShouldBe("Finance lease flow");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheScopeRulePicksADocumentTypeWithItsSettings()
    {
        var effective = ScopedDefinitions.Effective<TypeDefinition>([new TypeDefinition("Lease", "Lease", Rayburn)], Rayburn, Finance, "Lease", NullLogger.Instance);

        effective.HasSucceeded(out var picked).ShouldBeTrue(effective.CurrentMessage);
        picked.ShouldNotBeNull().Definition.HideAfterRecordedDays.ShouldBe(30);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void EachReadCommandRefusesAnUnnamedTenantAndAcceptsANamedOne()
    {
        new ReadDocumentTypeDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();
        new ReadAttributeDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();
        new ReadRequirementRuleDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();
        new ReadWorkflowStageDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();
        new ReadWorkflowDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();
        new ReadReminderRuleDefinitionsCommand(Guid.Empty, null).FirstProblem().ShouldNotBeNull();

        new ReadDocumentTypeDefinitionsCommand(Rayburn, Finance).FirstProblem().ShouldBeNull();
        new ReadAttributeDefinitionsCommand(Rayburn, null).FirstProblem().ShouldBeNull();
        new ReadRequirementRuleDefinitionsCommand(Rayburn, null).FirstProblem().ShouldBeNull();
        new ReadWorkflowStageDefinitionsCommand(Rayburn, null).FirstProblem().ShouldBeNull();
        new ReadWorkflowDefinitionsCommand(Rayburn, null).FirstProblem().ShouldBeNull();
        new ReadReminderRuleDefinitionsCommand(Rayburn, null).FirstProblem().ShouldBeNull();
    }
}

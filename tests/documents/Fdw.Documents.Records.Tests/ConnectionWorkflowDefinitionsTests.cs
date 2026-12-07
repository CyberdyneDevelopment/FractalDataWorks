using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records.Tests;

/// <summary>
/// Tests for the widened definitions of FDW's document record store (FDW-9034): each new definition kind is read with its own command
/// from the organization's DocumentRecord connection, and a read for another tenant is refused before anything is sent.
/// </summary>
public sealed class ConnectionWorkflowDefinitionsTests
{
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Acme = new("11111111-0000-0000-0000-000000000004");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");

    private sealed record Workflow(string Code) : IWorkflowDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();
        public Guid? TenantId => null;
        public Guid? OrganizationId => null;
        public bool Locked => false;
        public string Name => Code;
        public string? Description => null;
    }

    private static (ConnectionDocumentRecordStore Store, Mock<IDocumentRecordConnection> Connection) Store()
    {
        var connection = new Mock<IDocumentRecordConnection>();
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IWorkflowDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IWorkflowDefinition>>.Success([new Workflow("Lease flow")]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IDocumentTypeDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IDocumentTypeDefinition>>.Success([]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IAttributeDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IAttributeDefinition>>.Success([]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IRequirementRuleDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IRequirementRuleDefinition>>.Success([]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IWorkflowStageDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IWorkflowStageDefinition>>.Success([]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IReminderRuleDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IReminderRuleDefinition>>.Success([]));
        return (new ConnectionDocumentRecordStore(connection.Object, Finance, Rayburn, [], NullLogger<ConnectionDocumentRecordStore>.Instance), connection);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task TheWorkflowsAreReadAsTheirCommandAndAnswerWhatTheConnectionHolds()
    {
        var (store, connection) = Store();

        var result = await store.Workflows.Rows(Rayburn, Finance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value.ShouldNotBeNull().Single().Code.ShouldBe("Lease flow");
        connection.Verify(
            c => c.Execute(It.Is<ReadWorkflowDefinitionsCommand>(command => command.TenantId == Rayburn && command.OrganizationId == Finance), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task EachWidenedKindIsReadWithItsOwnCommand()
    {
        var (store, connection) = Store();
        var token = TestContext.Current.CancellationToken;

        (await store.DocumentTypes.Rows(Rayburn, Finance, token)).IsSuccess.ShouldBeTrue();
        (await store.AttributeDefinitions.Rows(Rayburn, Finance, token)).IsSuccess.ShouldBeTrue();
        (await store.RequirementRules.Rows(Rayburn, Finance, token)).IsSuccess.ShouldBeTrue();
        (await store.WorkflowStages.Rows(Rayburn, Finance, token)).IsSuccess.ShouldBeTrue();
        (await store.ReminderRules.Rows(Rayburn, Finance, token)).IsSuccess.ShouldBeTrue();

        connection.Verify(c => c.Execute(It.IsAny<ReadDocumentTypeDefinitionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ReadAttributeDefinitionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ReadRequirementRuleDefinitionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ReadWorkflowStageDefinitionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ReadReminderRuleDefinitionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReadForAnotherTenantIsRefusedAndNothingIsSent()
    {
        var (store, connection) = Store();

        var result = await store.ReminderRules.Rows(Acme, null, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        connection.Verify(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IReminderRuleDefinition>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

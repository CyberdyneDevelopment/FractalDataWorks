using System;
using System.Collections.Generic;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records;

/// <summary>
/// FDW's one document record store (FDW-3673): every seam carried out as document record commands on the DocumentRecord connection an
/// organization was assigned. The storage, its tables if it has any, and how each command is done are the connection's.
/// </summary>
/// <remarks>
/// It is made for one organization of one tenant, and refuses a call that names another: a connection several organizations share must never
/// be asked for another organization's records.
/// </remarks>
public sealed class ConnectionDocumentRecordStore : IDocumentRecordStore
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionDocumentRecordStore"/> class with no link target sources, as in FDW 1.8.0.</summary>
    /// <remarks>FDW 1.8.0 asked only the connection where a link's target stands, which is the same as no source. This keeps that form (FDW 1.8.1 Breaking list); a caller that wants the owning packages' kinds passes their sources.</remarks>
    /// <param name="connection">The organization's DocumentRecord connection, already found fit for the purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="tenantId">The organization's tenant.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionDocumentRecordStore(IDocumentRecordConnection connection, Guid organizationId, Guid tenantId, ILogger<ConnectionDocumentRecordStore>? logger)
        : this(connection, organizationId, tenantId, [], logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ConnectionDocumentRecordStore"/> class.</summary>
    /// <param name="connection">The organization's DocumentRecord connection, already found fit for the purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="tenantId">The organization's tenant.</param>
    /// <param name="sources">The link target sources the owning packages registered; empty when no package declares a kind.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionDocumentRecordStore(IDocumentRecordConnection connection, Guid organizationId, Guid tenantId, IReadOnlyList<ILinkTargetSource> sources, ILogger<ConnectionDocumentRecordStore>? logger)
    {
        var storeLogger = logger ?? NullLogger<ConnectionDocumentRecordStore>.Instance;
        var runner = new DocumentRecordCommandRunner(connection, organizationId, tenantId, storeLogger);
        OrganizationId = organizationId;
        TenantId = tenantId;
        Records = new ConnectionDocumentRecords(runner);
        Media = new ConnectionDocumentMedia(runner);
        Tree = new ConnectionRecordTree(runner);
        Attributes = new ConnectionAttributeValues(runner);
        StateHistory = new ConnectionDocumentStateHistory(runner);
        Requirements = new ConnectionRecordRequirements(runner);
        Reminders = new ConnectionReminderLog(runner);
        RequirementHistory = new ConnectionRequirementHistory(runner);
        Revisions = new ConnectionOrganizationRevisions(runner);
        Targets = new ComposedLinkTargets(new ConnectionLinkTargets(runner), sources, tenantId, storeLogger);
        DocumentTypes = new ConnectionDocumentDefinitions<IDocumentTypeDefinition>(runner, DefinitionKinds.DocumentType, (tenant, organization) => new ReadDocumentTypeDefinitionsCommand(tenant, organization));
        AttributeDefinitions = new ConnectionDocumentDefinitions<IAttributeDefinition>(runner, DefinitionKinds.Attribute, (tenant, organization) => new ReadAttributeDefinitionsCommand(tenant, organization));
        RecordKinds = new ConnectionDocumentDefinitions<IRecordKindDefinition>(runner, DefinitionKinds.RecordKind, (tenant, organization) => new ReadRecordKindDefinitionsCommand(tenant, organization));
        WorkflowStages = new ConnectionDocumentDefinitions<IWorkflowStageDefinition>(runner, DefinitionKinds.WorkflowStage, (tenant, organization) => new ReadWorkflowStageDefinitionsCommand(tenant, organization));
        Workflows = new ConnectionDocumentDefinitions<IWorkflowDefinition>(runner, DefinitionKinds.Workflow, (tenant, organization) => new ReadWorkflowDefinitionsCommand(tenant, organization));
        ReminderRules = new ConnectionDocumentDefinitions<IReminderRuleDefinition>(runner, DefinitionKinds.ReminderRule, (tenant, organization) => new ReadReminderRuleDefinitionsCommand(tenant, organization));
        RequirementRules = new ConnectionDocumentDefinitions<IRequirementRuleDefinition>(runner, DefinitionKinds.RequirementRule, (tenant, organization) => new ReadRequirementRuleDefinitionsCommand(tenant, organization));
        LinkKinds = new ConnectionDocumentDefinitions<ILinkKindDefinition>(runner, DefinitionKinds.LinkKind, (tenant, organization) => new ReadLinkKindDefinitionsCommand(tenant, organization));
        RequirementStatuses = new ConnectionDocumentDefinitions<IRequirementStatusDefinition>(runner, DefinitionKinds.RequirementStatus, (tenant, organization) => new ReadRequirementStatusDefinitionsCommand(tenant, organization));
        RequirementOutcomes = new ConnectionDocumentDefinitions<IRequirementOutcomeDefinition>(runner, DefinitionKinds.RequirementOutcome, (tenant, organization) => new ReadRequirementOutcomeDefinitionsCommand(tenant, organization));
        Links = new ConnectionDocumentLinks(runner, LinkKinds, Targets);
    }

    /// <inheritdoc />
    public IDocumentRecords Records { get; }

    /// <inheritdoc />
    public IDocumentMedia Media { get; }

    /// <inheritdoc />
    public IRecordTree Tree { get; }

    /// <inheritdoc />
    public IAttributeValues Attributes { get; }

    /// <inheritdoc />
    public IDocumentStateHistory StateHistory { get; }

    /// <inheritdoc />
    public IRecordRequirements Requirements { get; }

    /// <inheritdoc />
    public Guid OrganizationId { get; }

    /// <inheritdoc />
    public Guid TenantId { get; }

    /// <inheritdoc />
    public IReminderLog Reminders { get; }

    /// <inheritdoc />
    public IRequirementHistory RequirementHistory { get; }

    /// <inheritdoc />
    public IOrganizationRevisions Revisions { get; }

    /// <inheritdoc />
    public IDocumentLinks Links { get; }

    /// <inheritdoc />
    public ILinkTargets Targets { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IDocumentTypeDefinition> DocumentTypes { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IAttributeDefinition> AttributeDefinitions { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IRecordKindDefinition> RecordKinds { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IWorkflowStageDefinition> WorkflowStages { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IWorkflowDefinition> Workflows { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IReminderRuleDefinition> ReminderRules { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IRequirementRuleDefinition> RequirementRules { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<ILinkKindDefinition> LinkKinds { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IRequirementStatusDefinition> RequirementStatuses { get; }

    /// <inheritdoc />
    public IDocumentDefinitions<IRequirementOutcomeDefinition> RequirementOutcomes { get; }
}

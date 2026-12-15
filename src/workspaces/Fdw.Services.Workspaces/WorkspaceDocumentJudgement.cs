using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Judges, before anything is written, that every definition an upload depends on is in force (FDW-8981): the document type, the two workflow stages (each a stage of that
/// type) and each link, with its link kind and its target, by the document layer's own rules.
/// </summary>
/// <remarks>
/// The link rule is the one the store runs again when it adds the link (<see cref="DocumentLinkRule"/>); asking it first means a refusal costs no stored file. A definition that
/// no level states is the layer's <c>DocumentDefinitionNotConfigured</c>, passed up; none is assumed.
/// </remarks>
internal sealed class WorkspaceDocumentJudgement
{
    private readonly WorkspaceDocumentSettings _settings;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentJudgement"/> class.</summary>
    /// <param name="settings">The names the definitions are asked for by.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceDocumentJudgement(WorkspaceDocumentSettings settings, ILogger logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Judges an upload.</summary>
    /// <param name="plan">The upload.</param>
    /// <param name="cancellationToken">Cancels the judgement.</param>
    /// <returns>Success, or the first refusal.</returns>
    public async Task<IGenericResult> Judge(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken = default)
    {
        var tenant = plan.TenantId;
        var organization = plan.Workspace.OrganizationId;
        var types = await plan.Records.DocumentTypes.Rows(tenant, organization, cancellationToken).ConfigureAwait(false);
        var type = InForce(types, tenant, organization, _settings.DocumentType);
        if (type.IsFailure)
            return type;

        var stages = await plan.Records.WorkflowStages.Rows(tenant, organization, cancellationToken).ConfigureAwait(false);
        var started = Stage(stages, tenant, organization, _settings.DocumentState);
        if (started.IsFailure)
            return started;

        var removed = Stage(stages, tenant, organization, _settings.RemovedDocumentState);
        if (removed.IsFailure)
            return removed;

        return await Links(plan, cancellationToken).ConfigureAwait(false);
    }

    private IGenericResult<T> InForce<T>(IGenericResult<IReadOnlyList<T>> rows, Guid tenantId, Guid organizationId, string code)
        where T : IScopedDefinition
    {
        if (rows.IsFailure || rows.Value is not { } found)
            return rows.ToNewResult<T>();

        var effective = ScopedDefinitions.Effective(found, tenantId, organizationId, code, _logger);
        return effective.IsFailure || effective.Value is not { } inForce
            ? effective.ToNewResult<T>()
            : GenericResult<T>.Success(inForce.Definition);
    }

    // A stage is in force for the document type only when it states that type: a stage of another type is not one of this type's stages, however its code reads.
    private IGenericResult Stage(IGenericResult<IReadOnlyList<IWorkflowStageDefinition>> rows, Guid tenantId, Guid organizationId, string code)
    {
        var stage = InForce(rows, tenantId, organizationId, code);
        if (stage.IsFailure || stage.Value is not { } definition)
            return stage;

        return string.Equals(definition.DocumentType, _settings.DocumentType, StringComparison.OrdinalIgnoreCase)
            ? GenericResult.Success()
            : GenericResult.Failure(
                DocumentRecordResultCodes.ByName("DocumentDefinitionNotConfigured"), _logger,
                ResultDetails.Create(
                    "Kind", "workflow stage of the document type '" + _settings.DocumentType + "'",
                    "Code", code,
                    "Scope", "organization '" + organizationId.ToString("D", CultureInfo.InvariantCulture) + "'"));
    }

    private async Task<IGenericResult> Links(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        var kinds = await plan.Records.LinkKinds.Rows(plan.TenantId, plan.Workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (kinds.IsFailure || kinds.Value is not { } rows)
            return kinds;

        foreach (var link in plan.Links)
        {
            var judged = await DocumentLinkRule.Check(link, plan.TenantId, rows, plan.Records.Targets, _logger, cancellationToken).ConfigureAwait(false);
            if (judged.IsFailure)
                return judged;
        }

        return GenericResult.Success();
    }
}

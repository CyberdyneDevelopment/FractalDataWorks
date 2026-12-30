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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Judge(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken = default)
    {
        var tenant = plan.TenantId;
        var organization = plan.Workspace.OrganizationId;
        var types = await plan.Records.DocumentTypes.Rows(tenant, organization, cancellationToken).ConfigureAwait(false);
        var type = InForce(types, tenant, organization, _settings.DocumentType);
        if (!type.IsSuccess)
            return type.PassUp();

        var stages = await plan.Records.WorkflowStages.Rows(tenant, organization, cancellationToken).ConfigureAwait(false);
        if (stages.IsCancelled)
            return stages.WithoutValue();

        var started = Stage(stages, tenant, organization, _settings.DocumentState);
        if (!started.IsSuccess)
            return started;

        var removed = Stage(stages, tenant, organization, _settings.RemovedDocumentState);
        if (!removed.IsSuccess)
            return removed;

        return await Links(plan, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes(30452, 40453, 91010)]
    [ReturnsCodesOfArgument(nameof(rows))]
    private Result<T> InForce<T>(Result<IReadOnlyList<T>> rows, Guid tenantId, Guid organizationId, string code)
        where T : IScopedDefinition
    {
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found)
            return rows.PassUp<T>();

        var effective = ScopedDefinitions.Effective(found, tenantId, organizationId, code, _logger);
        return !effective.HasSucceeded(out var effectiveValue) || effectiveValue is not { } inForce
            ? effective.PassUp<T>()
            : Result<T>.Succeeded(inForce.Definition);
    }

    // A stage is in force for the document type only when it states that type: a stage of another type is not one of this type's stages, however its code reads.
    [ReturnsResultCodes(30452, 40453, 90002, 91010)]
    [ReturnsCodesOfArgument(nameof(rows))]
    private Result Stage(Result<IReadOnlyList<IWorkflowStageDefinition>> rows, Guid tenantId, Guid organizationId, string code)
    {
        var stage = InForce(rows, tenantId, organizationId, code);
        if (!stage.HasSucceeded(out var stageValue) || stageValue is not { } definition)
            return stage.PassUp();

        return string.Equals(definition.DocumentType, _settings.DocumentType, StringComparison.OrdinalIgnoreCase)
            ? Result.Succeeded()
            : Failure.From(
                DocumentRecordResultCodes.ByName("DocumentDefinitionNotConfigured"), _logger,
                ResultDetails.Create(
                    "Kind", "workflow stage of the document type '" + _settings.DocumentType + "'",
                    "Code", code,
                    "Scope", "organization '" + organizationId.ToString("D", CultureInfo.InvariantCulture) + "'"));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Links(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        var kinds = await plan.Records.LinkKinds.Rows(plan.TenantId, plan.Workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!kinds.HasSucceeded(out var kindsValue) || kindsValue is not { } rows)
            return kinds.PassUp();

        foreach (var link in plan.Links)
        {
            var judged = await DocumentLinkRule.Check(link, plan.TenantId, rows, plan.Records.Targets, _logger, cancellationToken).ConfigureAwait(false);
            if (!judged.IsSuccess)
                return judged;

        }

        return Result.Succeeded();
    }
}

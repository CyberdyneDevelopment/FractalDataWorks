using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Reads the templates of a tenant and copies one onto a new workspace.</summary>
/// <remarks>
/// The tenant is stated by the caller and the rows are cut to it here, not only by row security: a new organization's workspace is made by the platform, whose reads see
/// every tenant's rows.
/// </remarks>
public sealed class WorkspaceTemplates : IWorkspaceTemplates
{
    private const string DomainName = "WorkspaceTemplate";

    private readonly IWorkspaceTemplateConfigurationProvider _templates;
    private readonly WorkspaceItemTypeLimit _limit;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplates"/> class.</summary>
    /// <param name="templates">Reads the templates.</param>
    /// <param name="settings">Reads the item types a tenant lets its workspaces hold.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceTemplates(IWorkspaceTemplateConfigurationProvider templates, IInheritedSettings settings, ILogger<WorkspaceTemplates>? logger = null)
    {
        _templates = templates;
        _logger = logger ?? NullLogger<WorkspaceTemplates>.Instance;
        _limit = new WorkspaceItemTypeLimit(settings, _logger);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<IWorkspaceTemplateImplementationConfiguration>>> Of(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var read = await _templates.Get(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } all) return read;

        var own = all.Where(template => template.TenantId == tenantId).ToList();
        var ownNames = own.Select(template => template.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shared = all.Where(template => IsShared(template) && template.TenantId != tenantId && !ownNames.Contains(template.Name));
        return GenericResult<IReadOnlyList<IWorkspaceTemplateImplementationConfiguration>>.Success(
            [.. own.Concat(shared).OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IWorkspaceTemplateImplementationConfiguration>> Choose(WorkspaceTemplateRequest request, CancellationToken cancellationToken = default)
    {
        var read = await Of(request.TenantId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } templates) return read.ToNewResult<IWorkspaceTemplateImplementationConfiguration>();

        var chosen = string.IsNullOrWhiteSpace(request.Template) ? Default(request, templates) : Named(request, request.Template, templates);
        if (chosen.IsFailure || chosen.Value is not { } template) return chosen;

        var allowed = await _limit.Check(request.WorkspaceName, request.TenantId, [.. ItemTypes(template)], cancellationToken).ConfigureAwait(false);
        return allowed.IsFailure ? allowed.ToNewResult<IWorkspaceTemplateImplementationConfiguration>() : chosen;
    }

    /// <inheritdoc/>
    public void Apply(IWorkspaceTemplateImplementationConfiguration template, IWorkspaceImplementationConfiguration workspace)
    {
        var now = DateTimeOffset.UtcNow;
        workspace.HoldsDevelopmentWork = template.HoldsDevelopmentWork;
        workspace.AcceptsPromotions = template.AcceptsPromotions;
        workspace.ItemTypes = [.. ItemTypes(template).Select(itemType => new WorkspaceItemTypeConfiguration { Id = Guid.CreateVersion7(), Name = itemType, CreateDate = now })];
        workspace.Roles = [.. template.Roles.Where(role => role.IsCurrent && !role.IsDeleted).Select(role => new WorkspaceRoleConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = role.Name,
            Rank = role.Rank,
            MayChangeWorkspace = role.MayChangeWorkspace,
            MayManageMembers = role.MayManageMembers,
            CreateDate = now,
        })];
        workspace.RoleRights = [.. template.RoleRights.Where(right => right.IsCurrent && !right.IsDeleted).Select(right => new WorkspaceRoleRightConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = right.Name,
            RoleName = right.RoleName,
            ItemType = right.ItemType,
            MayView = right.MayView,
            MayRead = right.MayRead,
            MayAdd = right.MayAdd,
            MayManage = right.MayManage,
            CreateDate = now,
        })];
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IWorkspaceTemplateImplementationConfiguration>> Save(
        Guid tenantId, StatedTemplate template, CancellationToken cancellationToken = default)
    {
        var valid = Check(template);
        if (valid.IsFailure) return valid.ToNewResult<IWorkspaceTemplateImplementationConfiguration>();

        var read = await _templates.Get(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } all) return read.ToNewResult<IWorkspaceTemplateImplementationConfiguration>();

        var own = all.Where(known => known.TenantId == tenantId).ToList();
        var existing = own.FirstOrDefault(known => string.Equals(known.Name, template.Name, StringComparison.OrdinalIgnoreCase));
        var single = OneDefault(template, own, existing);
        if (single.IsFailure) return single.ToNewResult<IWorkspaceTemplateImplementationConfiguration>();

        var record = existing is null
            ? new WorkspaceTemplateConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = template.Name,
                Domain = DomainName,
                Implementation = WorkspaceTemplateConfigurationProvider.ImplementationName,
                TenantId = tenantId,
                CreateDate = DateTimeOffset.UtcNow,
            }
            : existing;
        Fill(record, template);
        var saved = existing is null
            ? await _templates.Create(record, DomainName, record.Implementation, record.Name, cancellationToken).ConfigureAwait(false)
            : await _templates.Update(record, DomainName, record.Implementation, record.Name, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<IWorkspaceTemplateImplementationConfiguration>()
            : GenericResult<IWorkspaceTemplateImplementationConfiguration>.Success(record);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Remove(Guid tenantId, string name, CancellationToken cancellationToken = default)
    {
        var read = await _templates.Get(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } all) return read;

        var own = all.FirstOrDefault(known => known.TenantId == tenantId && string.Equals(known.Name, name, StringComparison.OrdinalIgnoreCase));
        return own is null
            ? GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceTemplateNotFound"), _logger, ResultDetails.Create("name", name))
            : await _templates.Delete(own.Id, cancellationToken).ConfigureAwait(false);
    }

    private IGenericResult Check(StatedTemplate template)
    {
        if (string.IsNullOrWhiteSpace(template.Name) || string.IsNullOrWhiteSpace(template.SingularName) || string.IsNullOrWhiteSpace(template.PluralName))
        {
            return GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceTemplateInvalid"), _logger,
                ResultDetails.Create("name", template.Name, "reason", "it needs a name, and what one and what several of its workspaces are called"));
        }

        foreach (var itemType in template.ItemTypes)
        {
            var known = WorkspaceContentRules.ItemType(template.Name, itemType, _logger);
            if (known.IsFailure) return known;
        }

        var twice = template.ItemTypes.GroupBy(itemType => itemType, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        return twice is null
            ? Roles(template)
            : GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeStatedWrongly"), _logger,
                ResultDetails.Create("name", template.Name, "itemType", twice.Key, "reason", "it is stated more than once"));
    }

    private IGenericResult Roles(StatedTemplate template)
    {
        foreach (var role in template.Roles)
        {
            var valid = WorkspaceContentRules.Role(template.Name, role, _logger);
            if (valid.IsFailure) return valid;
        }

        var twice = template.Roles.GroupBy(role => role.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        return twice is null
            ? GenericResult.Success()
            : GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceRoleInvalid"), _logger,
                ResultDetails.Create("name", template.Name, "role", twice.Key, "reason", "it is stated more than once"));
    }

    // Puts what is stated on the record. A row that stays keeps its id, so the save makes a new version of it and never a second row of the same name.
    private static void Fill(IWorkspaceTemplateImplementationConfiguration record, StatedTemplate template)
    {
        var now = DateTimeOffset.UtcNow;
        (record.SingularName, record.PluralName) = (template.SingularName, template.PluralName);
        (record.IsOffered, record.IsDefault) = (template.IsOffered, template.IsDefault);
        (record.HoldsDevelopmentWork, record.AcceptsPromotions) = (template.HoldsDevelopmentWork, template.AcceptsPromotions);
        record.ModifyDate = now;

        var (itemTypes, roles, rights) = (record.ItemTypes, record.Roles, record.RoleRights);
        record.ItemTypes = [.. template.ItemTypes.Select(name =>
            itemTypes.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.Ordinal)) is { } kept
                ? kept
                : new WorkspaceTemplateItemTypeConfiguration { Id = Guid.CreateVersion7(), Name = name, CreateDate = now })];
        record.Roles = [.. template.Roles.Select(role =>
        {
            var row = roles.FirstOrDefault(known => string.Equals(known.Name, role.Name, StringComparison.OrdinalIgnoreCase)) is { } kept
                ? kept
                : new WorkspaceTemplateRoleConfiguration { Id = Guid.CreateVersion7(), CreateDate = now };
            (row.Name, row.Rank, row.MayChangeWorkspace, row.MayManageMembers) = (role.Name, role.Rank, role.MayChangeWorkspace, role.MayManageMembers);
            return row;
        })];
        record.RoleRights = [.. template.Roles.SelectMany(role => role.Rights.Select(stated =>
        {
            var row = rights.FirstOrDefault(known => string.Equals(known.RoleName, role.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(known.ItemType, stated.ItemType, StringComparison.Ordinal)) is { } kept
                ? kept
                : new WorkspaceTemplateRoleRightConfiguration { Id = Guid.CreateVersion7(), CreateDate = now };
            (row.Name, row.RoleName, row.ItemType) = (string.Concat(role.Name, "/", stated.ItemType), role.Name, stated.ItemType);
            (row.MayView, row.MayRead, row.MayAdd, row.MayManage) = (stated.Rights.MayView, stated.Rights.MayRead, stated.Rights.MayAdd, stated.Rights.MayManage);
            return row;
        }))];
    }

    // A tenant has one default of its own at most; the index on the table holds the same rule for two saves at once.
    private IGenericResult OneDefault(
        StatedTemplate template, IReadOnlyList<IWorkspaceTemplateImplementationConfiguration> own, IWorkspaceTemplateImplementationConfiguration? existing)
    {
        var other = template.IsDefault ? own.FirstOrDefault(known => known.IsDefault && !ReferenceEquals(known, existing)) : null;
        return other is null
            ? GenericResult.Success()
            : GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceTemplateDefaultTaken"), _logger, ResultDetails.Create("name", template.Name, "other", other.Name));
    }

    private IGenericResult<IWorkspaceTemplateImplementationConfiguration> Named(
        WorkspaceTemplateRequest request, string name, IReadOnlyList<IWorkspaceTemplateImplementationConfiguration> templates)
    {
        var named = templates.FirstOrDefault(template => string.Equals(template.Name, name, StringComparison.OrdinalIgnoreCase));
        return named is null || (request.OfferedOnly && !named.IsOffered)
            ? GenericResult<IWorkspaceTemplateImplementationConfiguration>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceTemplateUnknown"), _logger, ResultDetails.Create("name", request.WorkspaceName, "template", name))
            : GenericResult<IWorkspaceTemplateImplementationConfiguration>.Success(named);
    }

    private IGenericResult<IWorkspaceTemplateImplementationConfiguration> Default(
        WorkspaceTemplateRequest request, IReadOnlyList<IWorkspaceTemplateImplementationConfiguration> templates)
    {
        var defaults = templates.Where(template => template.IsDefault).ToList();
        var own = defaults.Where(template => template.TenantId == request.TenantId).ToList();
        var standing = own.Count > 0 ? own : defaults;
        return standing.Count == 1
            ? GenericResult<IWorkspaceTemplateImplementationConfiguration>.Success(standing[0])
            : GenericResult<IWorkspaceTemplateImplementationConfiguration>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceTemplateDefaultUnclear"), _logger,
                ResultDetails.Create(
                    "name", request.WorkspaceName,
                    "reason", standing.Count == 0
                        ? "no template is the default"
                        : string.Concat("more than one template is the default: ", string.Join(", ", standing.Select(template => template.Name)))));
    }

    private static IEnumerable<string> ItemTypes(IWorkspaceTemplateImplementationConfiguration template)
        => template.ItemTypes.Where(itemType => itemType.IsCurrent && !itemType.IsDeleted).Select(itemType => itemType.Name);

    // The tenants whose rows every tenant reads.
    private static bool IsShared(IWorkspaceTemplateImplementationConfiguration template)
        => template.TenantId == PlatformTenants.GlobalTenant || template.TenantId == PlatformTenants.DefaultTenant;
}

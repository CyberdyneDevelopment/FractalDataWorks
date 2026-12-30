using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>The templates a tenant's workspaces are made from.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceTemplates
{
    /// <summary>Lists the templates of a tenant: its own, and those every tenant shares except where the tenant has its own of the same name.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The templates, in name order.</returns>
    Task<Result<IReadOnlyList<IWorkspaceTemplateImplementationConfiguration>>> Of(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Finds the template a workspace is to be made from.</summary>
    /// <param name="request">What was asked for.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The named template, or the default one when none is named: the tenant's own default before the one every tenant shares. A name the tenant has no template of, or no
    /// one default, is a coded refusal; so is a template that holds an item type the tenant does not let its workspaces hold.
    /// </returns>
    Task<Result<IWorkspaceTemplateImplementationConfiguration>> Choose(WorkspaceTemplateRequest request, CancellationToken cancellationToken = default);

    /// <summary>Puts what a template gives on a workspace that is about to be made: the two settings, and a copy of the item types, the roles and their rights.</summary>
    /// <param name="template">The template.</param>
    /// <param name="workspace">The workspace, not yet written.</param>
    void Apply(IWorkspaceTemplateImplementationConfiguration template, IWorkspaceImplementationConfiguration workspace);

    /// <summary>Adds a template to a tenant, or changes the tenant's one of that name to what is stated.</summary>
    /// <param name="tenantId">The tenant, which is the one the caller acts in.</param>
    /// <param name="template">The template.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The template as saved; or the refusal of an item type, of a role or of a second default. No workspace changes with it.</returns>
    Task<Result<IWorkspaceTemplateImplementationConfiguration>> Save(Guid tenantId, StatedTemplate template, CancellationToken cancellationToken = default);

    /// <summary>Removes a template of a tenant. The workspaces made from it stay as they are.</summary>
    /// <param name="tenantId">The tenant, which is the one the caller acts in.</param>
    /// <param name="name">The template's name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; or a not-found failure when the tenant has none of its own by that name.</returns>
    Task<Result> Remove(Guid tenantId, string name, CancellationToken cancellationToken = default);
}

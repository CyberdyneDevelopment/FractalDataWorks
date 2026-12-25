using System;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The workspace made with an organization, as its default.</summary>
/// <param name="OwnerUserId">The person who owns the workspace.</param>
/// <param name="Template">The name of the workspace template it is made from; <see langword="null"/> for the one that is the default.</param>
public sealed record NewOrganizationWorkspace(Guid OwnerUserId, string? Template = null);

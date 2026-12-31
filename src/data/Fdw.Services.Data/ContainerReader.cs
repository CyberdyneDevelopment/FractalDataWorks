using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Data;

/// <summary>Who reads a container, as <see cref="ContainerReads"/> judges a read.</summary>
/// <param name="Caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
/// <param name="SystemRoles">The host's system roles; without them nobody administers the platform.</param>
/// <param name="PrivilegedReadPermission">The permission for a privileged column, or <see langword="null"/> when none is configured.</param>
public sealed record ContainerReader(IAuthenticationContext? Caller, ISystemRoleConfiguration? SystemRoles, string? PrivilegedReadPermission);

using System;

namespace Fdw.Services.Authentication.Abstractions.Security;

/// <summary>
/// Well-known, reserved <see cref="Guid"/> identities used by the authentication/RLS session-context
/// mechanism. Not a fallback value — this is a deliberate, explicitly user-approved sentinel principal
/// with a fixed, documented meaning, not an "if missing then assume X" default.
/// </summary>
public static class AuthConstants
{
    /// <summary>
    /// The issuer a token carries when this platform signed it, as opposed to one signed by a foreign authority.
    /// </summary>
    /// <remarks>
    /// Here, not on a step, because more than one step names it: the step that proves a password and the step
    /// that switches tenant both stamp their subject with it, and neither should need the other's package.
    /// </remarks>
    public const string LocalIssuer = "local";

    /// <summary>
    /// The policy name an endpoint declares to require a platform administrator: the Admin role held while
    /// acting in the global tenant. It is not a permission; no token carries it as a <c>perm</c> claim.
    /// </summary>
    /// <remarks>
    /// Here because both the policy provider that answers it and the permission pre-processor that must leave
    /// it alone read the same name.
    /// </remarks>
    public const string PlatformAdminPolicy = "system:admin";

    /// <summary>
    /// The reserved "deny-everywhere" principal <c>UserId</c> that <c>MsSqlConnection</c> sets on
    /// <c>SESSION_CONTEXT('UserId')</c> whenever no real, Guid-identified, authenticated principal is
    /// established for the current call flow (and the call is not an explicit
    /// <see cref="SystemAuthenticationContext"/> elevation).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why a real, non-null Guid rather than leaving <c>UserId</c> unset: <c>security.fn_TenantFilter</c>
    /// (unchanged) treats <c>SESSION_CONTEXT('UserId') IS NULL</c> as Mode 1 — the full-visibility
    /// system bypass. The application must NEVER send a null <c>UserId</c> itself; only the one
    /// deliberate <see cref="SystemAuthenticationContext"/> elevation is allowed to leave it unset.
    /// Every other case — no <see cref="IAuthenticationContext"/> established at all, or one whose
    /// <see cref="IAuthenticationContext.UserId"/> is not a parseable <see cref="Guid"/> — resolves to
    /// THIS reserved principal instead of falling through to the same bypass.
    /// </para>
    /// <para>
    /// This identity holds zero <c>tenant.TenantOrgAccess</c> grants — by construction, no seed or
    /// migration will ever insert a row for it — so every tenant-scoped RLS branch in
    /// <c>fn_TenantFilter</c> denies it. It falls through only to the shared/system-row branch
    /// (<c>TenantId IS NULL AND VisibilityGroupId IS NULL</c>), i.e. "deny everywhere tenant-scoped,"
    /// exactly like any other authenticated-but-tenant-less caller.
    /// </para>
    /// <para>
    /// Deliberately NOT <see cref="Guid.Empty"/> — a value that could plausibly appear by accident
    /// from an uninitialized field or a default struct value. All-<c>F</c>s is obviously reserved and
    /// cannot collide with an app-minted <c>Guid.CreateVersion7()</c> identity.
    /// </para>
    /// </remarks>
    public static readonly Guid NoAccessPrincipalId = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    /// <summary>
    /// The global tenant: acting in it reaches every tenant's rows but the system tenant's (<c>security.fn_TenantFilter</c>).
    /// </summary>
    /// <remarks>
    /// Here because the database's tenant rule fixes the value: <c>security.fn_TenantFilter</c> and <c>security.fn_TenantWriteFilter</c> compare the
    /// acting tenant with it literally, so code that must give the same answer where no row-level security stands (the operational store, FDW-7989)
    /// compares with the same value, not with whichever tenant row says <c>IsGlobal</c>.
    /// </remarks>
    public static readonly Guid GlobalTenantId = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    /// <summary>
    /// The system tenant: its rows are read only from the system context, whoever acts in the global tenant (<c>security.fn_TenantFilter</c>).
    /// </summary>
    /// <remarks>Here for the reason <see cref="GlobalTenantId"/> is: the database's tenant rule states the value literally, and no tenant row marks it.</remarks>
    public static readonly Guid SystemTenantId = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");
}

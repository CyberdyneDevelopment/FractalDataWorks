using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Authorization.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// Answers whether a user could sign in by a method, from the enabled flows' stated requirements.
/// </summary>
/// <remarks>
/// Permissions are resolved in the tenant the user's sign-in lands in (their default membership), the
/// same tenant an API key acts in. That is the tenant a gated step sees the baked permissions of.
/// </remarks>
public sealed class SignInMethodAdmission : ISignInMethodAdmission
{
    private readonly IAuthenticationFlowProvider _flows;
    private readonly ITenantResolver _tenants;
    private readonly IUserPermissions _permissions;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly Func<string, IAuthenticationStep?> _step;
    private readonly ILogger<SignInMethodAdmission> _logger;

    /// <summary>Initializes a new instance of the <see cref="SignInMethodAdmission"/> class.</summary>
    /// <param name="flows">Supplies the enabled, valid flows.</param>
    /// <param name="tenants">Supplies the tenant a user's sign-in lands in.</param>
    /// <param name="permissions">Resolves what the user holds there.</param>
    /// <param name="authContextAccessor">Establishes the trusted context for the permission read.</param>
    /// <param name="step">How a name becomes a step, to read which methods a flow proves.</param>
    /// <param name="logger">The logger.</param>
    public SignInMethodAdmission(
        IAuthenticationFlowProvider flows,
        ITenantResolver tenants,
        IUserPermissions permissions,
        IAuthenticationContextAccessor authContextAccessor,
        Func<string, IAuthenticationStep?> step,
        ILogger<SignInMethodAdmission>? logger = null)
    {
        _flows = flows;
        _tenants = tenants;
        _permissions = permissions;
        _authContextAccessor = authContextAccessor;
        _step = step;
        _logger = logger ?? NullLogger<SignInMethodAdmission>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> MayUse(
        Guid userId, string authenticationMethod, CancellationToken cancellationToken = default)
    {
        var proving = await Proving(authenticationMethod, cancellationToken).ConfigureAwait(false);
        if (!proving.HasSucceeded(out var provingValue))
            return proving.PassUp<bool>();

        // Resolved only when a gated flow needs it: an open flow answers without a permission read.
        if (provingValue!.Count == 0 || provingValue.Exists(f => f.RequiredPermissions.Count == 0))
            return Result<bool>.Succeeded(Decide(provingValue, new HashSet<string>(StringComparer.OrdinalIgnoreCase), authenticationMethod, userId.ToString()));

        var held = await Held(userId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp<bool>();

        return Result<bool>.Succeeded(Decide(provingValue, heldValue!, authenticationMethod, userId.ToString()));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> MayUse(
        IReadOnlyCollection<string> heldPermissions, string authenticationMethod, CancellationToken cancellationToken = default)
    {
        var proving = await Proving(authenticationMethod, cancellationToken).ConfigureAwait(false);
        if (!proving.HasSucceeded(out var provingValue))
            return proving.PassUp<bool>();

        return Result<bool>.Succeeded(Decide(
            provingValue!, new HashSet<string>(heldPermissions, StringComparer.OrdinalIgnoreCase),
            authenticationMethod, "an account not yet created"));
    }

    // The enabled flows whose steps prove the method.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<AuthenticationFlow>>> Proving(
        string authenticationMethod, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authenticationMethod))
            return Failure.From(SignInAdmissionLog<SignInMethodAdmission>.MethodMissing(_logger));

        var flows = await _flows.Get(cancellationToken).ConfigureAwait(false);
        if (!flows.HasSucceeded(out var flowsValue) || flowsValue is null)
            return flows.PassUp<List<AuthenticationFlow>>();

        // A flow whose federated authority cannot be read does not prove the method, and says why; that reason decides only when no other flow proves it. A password flow must
        // not be refused because an unrelated flow's authority is not declared.
        var proving = new List<AuthenticationFlow>();
        var unreadable = new UnreadableAuthorities();
        foreach (var flow in flowsValue)
        {
            var proves = await Proves(flow, authenticationMethod, cancellationToken).ConfigureAwait(false);
            if (proves.IsCancelled)
                return proves.PassUp<List<AuthenticationFlow>>();

            if (!proves.HasSucceeded(out var provesValue))
            {
                unreadable.Add(proves.WithoutValue());
            }
            else if (provesValue)
                proving.Add(flow);
        }

        if (proving.Count == 0)
        {
            var no = unreadable.No();
            return no.IsSuccess ? Result<List<AuthenticationFlow>>.Succeeded(proving) : no.PassUp<List<AuthenticationFlow>>();
        }

        unreadable.End(reason => SignInAdmissionLog<SignInMethodAdmission>.AuthorityNotRead(_logger, authenticationMethod, reason.Message));
        return Result<List<AuthenticationFlow>>.Succeeded(proving);
    }

    // A step proves what it declares and, when it relays an authority, what the authority its settings in this flow name permits (FDW-4697).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Proves(AuthenticationFlow flow, string authenticationMethod, CancellationToken cancellationToken)
    {
        // What the flow answers when no step proves the method: no, or the authorities that could not be read.
        var unreadable = new UnreadableAuthorities();
        foreach (var entry in flow.Steps)
        {
            if (_step(entry.Name) is not { } step)
                continue;

            var methods = await StepMethods.Of(step, entry.Configuration, cancellationToken).ConfigureAwait(false);
            if (methods.IsCancelled)
                return methods.PassUp<bool>();

            if (!methods.HasSucceeded(out var methodsValue))
            {
                unreadable.Add(methods.WithoutValue());
            }
            else if (methodsValue is not null && methodsValue.Contains(authenticationMethod, StringComparer.Ordinal))
            {
                unreadable.End(reason => SignInAdmissionLog<SignInMethodAdmission>.AuthorityNotRead(_logger, authenticationMethod, reason.Message));
                return Result<bool>.Succeeded(true);
            }
        }

        // Another step of the flow proves the method before an unreadable authority is held against it.
        return unreadable.No();
    }

    // One flow proving the method admits the principal: an open one admits everyone, a gated one those
    // holding all it requires. No flow proving the method admits nobody.
    private bool Decide(List<AuthenticationFlow> proving, ISet<string> held, string authenticationMethod, string who)
    {
        if (proving.Count == 0)
        {
            SignInAdmissionLog<SignInMethodAdmission>.NoFlowProvesMethod(_logger, authenticationMethod);
            return false;
        }

        if (proving.Find(f => f.RequiredPermissions.Count == 0) is { } open)
        {
            SignInAdmissionLog<SignInMethodAdmission>.AdmittedByOpenFlow(_logger, who, authenticationMethod, open.Name);
            return true;
        }

        if (proving.Find(f => f.RequiredPermissions.All(held.Contains)) is { } admitting)
        {
            SignInAdmissionLog<SignInMethodAdmission>.AdmittedByGatedFlow(_logger, who, authenticationMethod, admitting.Name);
            return true;
        }

        SignInAdmissionLog<SignInMethodAdmission>.NotAdmitted(_logger, who, authenticationMethod,
            string.Join(", ", proving.Select(f => f.Name + " [" + string.Join(", ", f.RequiredPermissions) + "]")));
        return false;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HashSet<string>>> Held(Guid userId, CancellationToken cancellationToken)
    {
        // The caller is acting on somebody else's account, whose roles live in a tenant the caller
        // may not see; this read is the platform's own authentication question, as at sign-in.
        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        var tenant = await _tenants.TenantFor(userId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<HashSet<string>>();

        var resolved = await _permissions
            .Get(userId.ToString(), tenantValue, orgId: null, cancellationToken)
            .ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<HashSet<string>>();
        if (resolvedValue is not { } authorization)
            return Failure.From(SignInAdmissionLog<SignInMethodAdmission>.PermissionsUnresolved(_logger, userId));

        return Result<HashSet<string>>.Succeeded(new HashSet<string>(authorization.Permissions, StringComparer.OrdinalIgnoreCase));
    }
}

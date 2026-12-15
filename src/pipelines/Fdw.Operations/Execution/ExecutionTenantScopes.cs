using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>
/// The one maker of tenant scopes (<see cref="IExecutionTenantScopes"/>): it finds the caller's kind (<see cref="ExecutionCallerKinds"/>) and
/// reads for it the server settings and memberships the kind asks about.
/// </summary>
/// <remarks>
/// The settings and memberships are the platform's own policy, read under a system context so that what a caller may see never decides what the
/// caller reaches. A server setting row that is active wins over the value the host declares.
/// </remarks>
public sealed class ExecutionTenantScopes : IExecutionTenantScopes, IExecutionReachFacts
{
    private readonly IServerSettingConfigurationProvider _settings;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IReadOnlyDictionary<string, object> _declared;
    private readonly IUserTenantsHeld? _memberships;
    private readonly ILogger<ExecutionTenantScopes> _logger;

    /// <summary>Initializes a new instance of the <see cref="ExecutionTenantScopes"/> class.</summary>
    /// <param name="settings">Reads the server setting rows.</param>
    /// <param name="authContext">Holds the caller, elevated around this class's own reads.</param>
    /// <param name="declared">The value the host declares for each setting of <see cref="ExecutionReachSettings"/> and for the manual trigger's tenant, by name.</param>
    /// <param name="memberships">Reads a person's memberships, or null in a host that registers no reader.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionTenantScopes(
        IServerSettingConfigurationProvider settings,
        IAuthenticationContextAccessor authContext,
        IReadOnlyDictionary<string, object> declared,
        IUserTenantsHeld? memberships,
        ILogger<ExecutionTenantScopes>? logger = null)
    {
        _settings = settings;
        _authContext = authContext;
        _declared = declared;
        _memberships = memberships;
        _logger = logger ?? NullLogger<ExecutionTenantScopes>.Instance;
    }

    /// <inheritdoc />
    public Task<IGenericResult<ExecutionTenantScope>> ToReadItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).ItemsToRead(caller, this, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<ExecutionTenantScope>> ToChangeItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).ItemsToChange(caller, this, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<ExecutionTenantScope>> ToReachRows(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).Rows(caller, this, cancellationToken);

    /// <inheritdoc />
    public async Task<IGenericResult> ReportWidenedReach(CancellationToken cancellationToken = default)
    {
        foreach (var setting in ExecutionReachSettings.All())
        {
            var on = await IsOn(setting, cancellationToken).ConfigureAwait(false);
            if (on.IsFailure)
                return on;

            if (!on.Value)
                continue;

            if (setting.NeedsMemberships && _memberships is null)
                return GenericResult.Failure(OperationsLog.ExecutionReachMembershipsNotRegistered(_logger, setting.Name));

            OperationsLog.ExecutionReachWidened(_logger, setting.Name);
        }

        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult<bool>> IsOn(IExecutionReachSetting setting, CancellationToken cancellationToken = default)
    {
        var read = await Stated(setting.Name, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<bool>();

        // A declared value is already a switch; a row's is text, which must say true or false.
        if (read.Value is bool declared)
            return GenericResult<bool>.Success(declared);

        var text = Convert.ToString(read.Value, CultureInfo.InvariantCulture) ?? string.Empty;
        return bool.TryParse(text, out var stated)
            ? GenericResult<bool>.Success(stated)
            : GenericResult<bool>.Failure(OperationsLog.ExecutionReachSettingNotTrueOrFalse(_logger, setting.Name, text));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<string>> ValueOf(string setting, CancellationToken cancellationToken = default)
    {
        var read = await Stated(setting, cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.ToNewResult<string>()
            : GenericResult<string>.Success(Convert.ToString(read.Value, CultureInfo.InvariantCulture) ?? string.Empty);
    }

    // What the setting states: the active server row's text, else the value the host declares; the platform's own policy, read under a system context so that
    // what a caller may see never decides what it reaches.
    private async Task<IGenericResult<object>> Stated(string setting, CancellationToken cancellationToken)
    {
        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var read = await _settings.Get(setting, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GenericResult.Caused(read, OperationsLog.ExecutionReachSettingUnread(_logger, setting)).ToNewResult<object>();
        }

        if (read.Value is { IsActive: true } row)
            return GenericResult<object>.Success(row.SettingValue);

        return _declared.TryGetValue(setting, out var declared)
            ? GenericResult<object>.Success(declared)
            : GenericResult<object>.Failure(OperationsLog.ExecutionReachSettingNotDeclared(_logger, setting));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<bool>> HoldsGlobalMembership(IAuthenticationContext caller, CancellationToken cancellationToken = default)
    {
        if (_memberships is null)
        {
            return GenericResult<bool>.Failure(OperationsLog.ExecutionReachMembershipsNotRegistered(
                _logger, ExecutionReachSettings.GlobalWorkloadReachesEveryTenant.Name));
        }

        // A principal that is no id holds no membership: the database's own rule joins the membership on the id.
        if (!Guid.TryParse(caller.UserId, out var principal))
            return GenericResult<bool>.Success(false);

        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var held = await _memberships.Get(principal, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GenericResult.Caused(held, OperationsLog.ExecutionReachMembershipUnread(_logger, principal)).ToNewResult<bool>();
        }

        return GenericResult<bool>.Success(held.Value!.Any(membership => membership.TenantId == AuthConstants.GlobalTenantId));
    }

    // The first kind, in precedence order, the caller is. Every caller is one: the last two kinds take any caller, and none.
    private static IExecutionCallerKind KindOf(IAuthenticationContext? caller)
        => ExecutionCallerKinds.All().OrderBy(kind => kind.Precedence).First(kind => kind.Is(caller));
}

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ExecutionTenantScope>> ToReadItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).ItemsToRead(caller, this, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ExecutionTenantScope>> ToChangeItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).ItemsToChange(caller, this, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ExecutionTenantScope>> ToReachRows(IAuthenticationContext? caller, CancellationToken cancellationToken = default)
        => KindOf(caller).Rows(caller, this, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> ReportWidenedReach(CancellationToken cancellationToken = default)
    {
        foreach (var setting in ExecutionReachSettings.All())
        {
            var on = await IsOn(setting, cancellationToken).ConfigureAwait(false);
            if (!on.HasSucceeded(out var onValue))
                return on.PassUp();

            if (!onValue)
                continue;

            if (setting.NeedsMemberships && _memberships is null)
                return Failure.From(OperationsLog<ExecutionTenantScopes>.ExecutionReachMembershipsNotRegistered(_logger, setting.Name));

            OperationsLog<ExecutionTenantScopes>.ExecutionReachWidened(_logger, setting.Name);
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IsOn(IExecutionReachSetting setting, CancellationToken cancellationToken = default)
    {
        var read = await Stated(setting.Name, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<bool>();

        // A declared value is already a switch; a row's is text, which must say true or false.
        if (readValue is bool declared)
            return Result<bool>.Succeeded(declared);

        var text = Convert.ToString(readValue, CultureInfo.InvariantCulture) ?? string.Empty;
        return bool.TryParse(text, out var stated)
            ? Result<bool>.Succeeded(stated)
            : Failure.From(OperationsLog<ExecutionTenantScopes>.ExecutionReachSettingNotTrueOrFalse(_logger, setting.Name, text));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> ValueOf(string setting, CancellationToken cancellationToken = default)
    {
        var read = await Stated(setting, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<string>()
            : Result<string>.Succeeded(Convert.ToString(readValue, CultureInfo.InvariantCulture) ?? string.Empty);
    }

    // What the setting states: the active server row's text, else the value the host declares; the platform's own policy, read under a system context so that
    // what a caller may see never decides what it reaches.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<object>> Stated(string setting, CancellationToken cancellationToken)
    {
        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var read = await _settings.Get(setting, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return read.Caused(OperationsLog<ExecutionTenantScopes>.ExecutionReachSettingUnread(_logger, setting)).WithoutValue().PassUp<object>();
        }

        if (readValue is { IsActive: true } row)
            return Result<object>.Succeeded(row.SettingValue);

        return _declared.TryGetValue(setting, out var declared)
            ? Result<object>.Succeeded(declared)
            : Failure.From(OperationsLog<ExecutionTenantScopes>.ExecutionReachSettingNotDeclared(_logger, setting));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> HoldsGlobalMembership(IAuthenticationContext caller, CancellationToken cancellationToken = default)
    {
        if (_memberships is null)
        {
            return Failure.From(OperationsLog<ExecutionTenantScopes>.ExecutionReachMembershipsNotRegistered(
                _logger, ExecutionReachSettings.GlobalWorkloadReachesEveryTenant.Name));
        }

        // A principal that is no id holds no membership: the database's own rule joins the membership on the id.
        if (!Guid.TryParse(caller.UserId, out var principal))
            return Result<bool>.Succeeded(false);

        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var held = await _memberships.Get(principal, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return held.Caused(OperationsLog<ExecutionTenantScopes>.ExecutionReachMembershipUnread(_logger, principal)).WithoutValue().PassUp<bool>();
        }

        return Result<bool>.Succeeded(heldValue!.Any(membership => membership.TenantId == AuthConstants.GlobalTenantId));
    }

    // The first kind, in precedence order, the caller is. Every caller is one: the last two kinds take any caller, and none.
    private static IExecutionCallerKind KindOf(IAuthenticationContext? caller)
        => ExecutionCallerKinds.All().OrderBy(kind => kind.Precedence).First(kind => kind.Is(caller));
}

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Services.Connections;

/// <summary>
/// Disables a connection when an evaluation fires with the DisableConnection consequence (FDW-3951).
/// </summary>
/// <remarks>
/// The firing names the connection as its subject, or (FDW-4192) is about a pipeline whose values name the connection its last counted failure came from
/// (<see cref="FailedConnectionValue.Name"/>). It carries the sentence saying which rule matched and the values it
/// named; that sentence is the reason recorded with the disabled state, and the evaluation and rule are who recorded it.
/// The state is stamped with the connection's own tenant, read from its row, whichever subject the firing is about, and only the connection's own tenant may disable it:
/// the firing's tenant is handed to <see cref="IConnectionDisabledStates.Disable"/>, which refuses another tenant's connection with a Forbidden failure. The platform may allow a rule owned
/// by the global tenant to disable any tenant's connection (a capability, so <see cref="ConnectionDisablingOption"/> declares it, strict by default, and a host changes it at registration
/// the way FDW-3823's tuning defaults are changed); a tenant that is not the global tenant never may.
/// A connection that is already disabled is left as it is. A failure to record the state fails the consequence, so the
/// firing is reported as not carried out instead of as done.
/// </remarks>
public sealed class ConnectionDisabler : IConnectionDisabler
{
    private readonly IConnectionDisabledStates _states;
    private readonly ITenantProvider _tenants;
    private readonly ConnectionDisablingOption _options;
    private readonly ILogger<ConnectionDisabler> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionDisabler"/> class.</summary>
    /// <param name="states">Where the disabled state of a connection is kept.</param>
    /// <param name="tenants">Tells whether the tenant of a rule is the global tenant.</param>
    /// <param name="options">The option that declares what the platform allows a rule to do; a host changes its defaults at registration.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionDisabler(
        IConnectionDisabledStates states,
        ITenantProvider tenants,
        ConnectionDisablingOption options,
        ILogger<ConnectionDisabler>? logger = null)
    {
        _states = states;
        _tenants = tenants;
        _options = options;
        _logger = logger ?? NullLogger<ConnectionDisabler>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Disable(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        var connection = ConnectionOf(firing);
        if (!connection.HasSucceeded(out var connectionValue))
        {
            return connection.PassUp();
        }

        var mayDisableOthers = await MayDisableOthers(firing, cancellationToken).ConfigureAwait(false);
        if (!mayDisableOthers.HasSucceeded(out var mayDisableOthersValue))
        {
            return mayDisableOthers.PassUp();
        }

        var disabled = await _states.Disable(
            connectionValue,
            firing.Subject.TenantId,
            mayDisableOthersValue,
            firing.Reason,
            FormattableString.Invariant($"evaluation '{firing.EvaluationName}' rule {firing.RuleNumber}"),
            cancellationToken).ConfigureAwait(false);

        return disabled.WithoutValue();
    }

    // Whether the rule's tenant may disable a connection another tenant owns: only when the platform allows it and the tenant is the global tenant. The tenant is read only when the
    // platform allows it at all, so the strict default asks nothing; a tenant that cannot be read fails the consequence and is never assumed to be global or not.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> MayDisableOthers(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken)
    {
        var allowed = _options.GlobalRulesMayDisableOthers(_logger);
        if (!allowed.HasSucceeded(out var allowedValue))
        {
            return allowed;
        }

        if (!allowedValue)
        {
            return Result<bool>.Succeeded(false);
        }

        var tenant = await _tenants.Get(firing.Subject.TenantId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.Caused(ConnectionDisabledLog<ConnectionDisabler>.RequestingTenantNotRead(_logger, firing.Subject.TenantId, firing.EvaluationName, tenant.NoValueReason().Message)).WithoutValue().PassUp<bool>();
        }

        if (tenantValue is null)
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabler>.RequestingTenantNotRead(_logger, firing.Subject.TenantId, firing.EvaluationName, tenant.NoValueReason().Message));
        }

        return Result<bool>.Succeeded(tenantValue.IsGlobal);
    }

    // The connection a firing disables: the subject itself when it is a connection; for a pipeline, the connection its values name. Any other subject, or a pipeline
    // whose values name none, is a failure and never a guess.
    [ReturnsResultCodeRange(90002, 90004)]
    private Result<Guid> ConnectionOf(PolicyFiring<IEvaluationSubject> firing)
    {
        if (string.Equals(firing.Subject.Kind.Name, EvaluationSubjectKinds.ByName("Connection").Name, StringComparison.OrdinalIgnoreCase))
        {
            return Result<Guid>.Succeeded(firing.Subject.SubjectId);
        }

        if (!string.Equals(firing.Subject.Kind.Name, EvaluationSubjectKinds.ByName("Pipeline").Name, StringComparison.OrdinalIgnoreCase))
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabler>.SubjectNotAConnection(_logger, firing.EvaluationName, firing.Subject.Kind.Name));
        }

        if (!firing.Values.TryGetValue(FailedConnectionValue.Name, out var named) || named is null)
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabler>.FailedConnectionNotNamed(
                _logger, firing.EvaluationName, firing.Subject.Kind.Name, firing.Subject.Name, FailedConnectionValue.Name));
        }

        return Guid.TryParse(Convert.ToString(named, CultureInfo.InvariantCulture), out var id) && id != Guid.Empty
            ? Result<Guid>.Succeeded(id)
            : Failure.From(ConnectionDisabledLog<ConnectionDisabler>.FailedConnectionNotAnId(
                _logger, firing.EvaluationName, firing.Subject.Kind.Name, firing.Subject.Name, FailedConnectionValue.Name));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.Answering;

/// <summary>
/// Judges a call under an answer policy (FDW-6142): the policy is <c>pipe.AnswerPolicy</c> and its calls <c>pipe.AnswerPolicyCall</c>, read through the platform's configuration gateway. What a call requires is the
/// requirement its row states, and the requirement judges it: no name is switched on here.
/// </summary>
/// <remarks>
/// <para>
/// The policy is read by name with the acting tenant's own row preferred over a shared one (FDW-10891): the read asks only for the acting tenant's rows and the platform's shared (global, default) ones, takes the
/// tenant's own when it has one, else a shared one, and refuses a name that more than one shared policy holds (<c>ConfigurationNameAmbiguous</c>). This is the FDW-10864 own-first-then-shared choice; the general
/// configuration read by name refuses any ambiguity with no own-first, and both stay on purpose. A read asked for with no acting tenant is refused, never defaulted.
/// </para>
/// <para>
/// Nothing is assumed. A policy that is not there, a call it does not list, a requirement that is none of <see cref="AnswerPolicyRequirements"/>, a requirement that needs a permission and states none (or states one it
/// does not need) and a policy that does not state a positive time are each a refusal of their own. A stored grant that was stated and cannot be read is a refusal too; a grant that was read and has ended, was revoked
/// or does not allow the permission leaves the call to the person.
/// </para>
/// </remarks>
public sealed class AnswerPolicies : IAnswerPolicies
{
    private const string PathName = "pipe";
    private const string PolicyContainerName = "AnswerPolicy";
    private const string CallContainerName = "AnswerPolicyCall";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IRunGrants _grants;
    private readonly TimeProvider _time;
    private readonly ILogger<AnswerPolicies> _logger;

    /// <summary>Initializes a new instance of the <see cref="AnswerPolicies"/> class.</summary>
    /// <param name="gateways">Gives the platform's configuration gateway.</param>
    /// <param name="authentication">Gives the acting tenant, whose own policy a read by name prefers.</param>
    /// <param name="grants">Reads the stored grant a call may be judged against.</param>
    /// <param name="time">The clock a grant's end is judged against.</param>
    /// <param name="logger">The logger.</param>
    public AnswerPolicies(IConfigurationGatewayProvider gateways, IAuthenticationContextAccessor authentication, IRunGrants grants, TimeProvider time, ILogger<AnswerPolicies>? logger = null)
    {
        _gateways = gateways;
        _authentication = authentication;
        _grants = grants;
        _time = time;
        _logger = logger ?? NullLogger<AnswerPolicies>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AnswerPolicyJudgment>> Judge(string policyName, string callName, Guid? grantId, CancellationToken cancellationToken = default)
    {
        var policy = await ReadPolicy(policyName, cancellationToken).ConfigureAwait(false);
        if (!policy.HasSucceeded(out var policyValue) || policyValue is not { } found)
            return policy.PassUp<AnswerPolicyJudgment>();

        var call = await ReadCall(found, callName, cancellationToken).ConfigureAwait(false);
        if (!call.HasSucceeded(out var callValue) || callValue is not { } listed)
            return call.PassUp<AnswerPolicyJudgment>();

        var requirement = RequirementOf(found.Name, listed);
        if (!requirement.HasSucceeded(out var requirementValue) || requirementValue is not { } stated)
            return requirement.PassUp<AnswerPolicyJudgment>();

        var covers = await GrantCovers(found.Name, stated, listed, grantId, cancellationToken).ConfigureAwait(false);
        if (!covers.HasSucceeded(out var coversValue))
            return covers.PassUp<AnswerPolicyJudgment>();

        var outcome = stated.Judge(coversValue);
        _ = AnswerPolicyLog<AnswerPolicies>.Judged(_logger, found.Name, listed.CallName, outcome.Name);
        return Result<AnswerPolicyJudgment>.Succeeded(new AnswerPolicyJudgment(found.Name, listed.CallName, outcome, found.ExpiresAfterSeconds));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AnswerPolicyRecord>> ReadPolicy(string policyName, CancellationToken cancellationToken)
    {
        if (_authentication.Current?.ActiveTenantId is not { } tenant)
            return Failure.From(AnswerPolicyLog<AnswerPolicies>.NoActingTenant(_logger, policyName));

        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    Equal("Name", policyName),
                    Equal("IsCurrent", true),
                    Equal("IsDeleted", false),
                    MemberScope.OrPlatform(MemberScope.OfTenant(tenant)),
                ],
            },
        };
        var rows = await Gateway().Execute<IEnumerable<AnswerPolicyRecord>>(
            new DataGatewayCall(new QueryCommand<AnswerPolicyRecord> { Filter = filter }, new DataStoreTarget(PlatformConnection.Name, PathName, PolicyContainerName)),
            cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled)
            return rows.PassUp<AnswerPolicyRecord>();

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.Caused(AnswerPolicyLog<AnswerPolicies>.NotRead(_logger, policyName, rows.CurrentMessage)).PassUp<AnswerPolicyRecord>();

        var found = rowsValue.ToList();
        var own = found.Where(row => row.TenantId == tenant).ToList();
        var chosen = own.Count > 0 ? own : found;
        return chosen.Count switch
        {
            0 => Failure.From(AnswerPolicyLog<AnswerPolicies>.PolicyNotFound(_logger, policyName)),
            1 when chosen[0].ExpiresAfterSeconds > 0 => Result<AnswerPolicyRecord>.Succeeded(chosen[0]),
            1 => Failure.From(AnswerPolicyLog<AnswerPolicies>.PolicyInvalid(_logger, policyName, "it states no positive time a request stays open")),
            _ => Failure.From(
                ServicesResultCodes.ByName("ConfigurationNameAmbiguous"),
                _logger,
                ResultDetails.Create("type", nameof(AnswerPolicyRecord), "name", policyName, "count", chosen.Count)),
        };
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AnswerPolicyCallRecord>> ReadCall(AnswerPolicyRecord policy, string callName, CancellationToken cancellationToken)
    {
        var rows = await Gateway().Execute<IEnumerable<AnswerPolicyCallRecord>>(
            Query.From<AnswerPolicyCallRecord>(PlatformConnection.Name, PathName, CallContainerName).Where("PolicyId", policy.Id).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled)
            return rows.PassUp<AnswerPolicyCallRecord>();

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.Caused(AnswerPolicyLog<AnswerPolicies>.NotRead(_logger, policy.Name, rows.CurrentMessage)).PassUp<AnswerPolicyCallRecord>();

        return rowsValue.FirstOrDefault(row => string.Equals(row.CallName, callName, StringComparison.OrdinalIgnoreCase)) is { } listed
            ? Result<AnswerPolicyCallRecord>.Succeeded(listed)
            : Failure.From(AnswerPolicyLog<AnswerPolicies>.CallNotListed(_logger, policy.Name, callName));
    }

    // The requirement a call row states: one of the requirements, which states a permission exactly when it needs one.
    [ReturnsResultCodes(21452)]
    private Result<IAnswerPolicyRequirement> RequirementOf(string policyName, AnswerPolicyCallRecord call)
    {
        var requirement = AnswerPolicyRequirements.ByName(call.RequirementName);
        if (ReferenceEquals(requirement, AnswerPolicyRequirements.NotFound))
            return Failure.From(AnswerPolicyLog<AnswerPolicies>.PolicyInvalid(_logger, policyName, $"call '{call.CallName}' states requirement '{call.RequirementName}', which is none of the requirements"));

        return !string.IsNullOrWhiteSpace(call.Permission) == requirement.NeedsPermission
            ? Result<IAnswerPolicyRequirement>.Succeeded(requirement)
            : Failure.From(AnswerPolicyLog<AnswerPolicies>.PolicyInvalid(
                _logger, policyName, $"call '{call.CallName}' under requirement '{requirement.Name}' {(requirement.NeedsPermission ? "states no permission, which it needs" : "states a permission, which it does not take")}"));
    }

    // A grant covers a call when it was read, has not ended or been revoked, and allows the call's permission. A requirement that takes no permission, or a run with no grant, is covered by none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> GrantCovers(
        string policyName, IAnswerPolicyRequirement requirement, AnswerPolicyCallRecord call, Guid? grantId, CancellationToken cancellationToken)
    {
        if (!requirement.NeedsPermission || grantId is not { } id || call.Permission is not { } permission)
            return Result<bool>.Succeeded(false);

        var read = await _grants.Read(id, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<bool>();

        if (!read.HasSucceeded(out var readValue) || readValue is not { } grant)
            return read.Caused(AnswerPolicyLog<AnswerPolicies>.NotRead(_logger, policyName, read.CurrentMessage)).PassUp<bool>();

        return Result<bool>.Succeeded(!grant.HasEnded(_time.GetUtcNow()) && grant.NotAllowed([permission]).Count == 0);
    }

    private static FilterCondition Equal(string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };

    private IDataGateway Gateway()
    {
        var found = _gateways.Get(PlatformConnection.Name);
        return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
            ? gateway
            : throw new InvalidOperationException($"No configuration gateway is available for '{PlatformConnection.Name}'; it must be declared in the host's configurationSchema.json, with the tables {PathName}.{PolicyContainerName} and {PathName}.{CallContainerName}.", new UnsuccessfulResultException(found.PassUp()));
    }
}

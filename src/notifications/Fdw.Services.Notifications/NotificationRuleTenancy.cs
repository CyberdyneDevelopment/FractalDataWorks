using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications;

/// <summary>
/// Decides whose runs a notification rule is told about: those of the tenant the rule belongs to, and those of every tenant when the rule is one of the platform's.
/// </summary>
/// <remarks>A run of the global tenant reads the rules of every tenant, so what a run can read does not say which rules it carries out; the rule's own tenant does.</remarks>
public static class NotificationRuleTenancy
{
    private const string IdColumn = "Id";
    private const string TenantColumn = "TenantId";

    /// <summary>Says whether a rule is told about what happened in a tenant.</summary>
    /// <param name="ruleTenantId">The tenant the rule belongs to.</param>
    /// <param name="tenantId">The tenant whose run, or whose subject, the notification is about.</param>
    /// <returns>
    /// <see langword="true"/> for a rule of that tenant and for a rule of the platform (<see cref="PlatformTenants.Shared"/>); <see langword="false"/> for a rule of any other tenant.
    /// </returns>
    public static bool Hears(Guid ruleTenantId, Guid tenantId) => ruleTenantId == tenantId || PlatformTenants.Shared.Contains(ruleTenantId);

    /// <summary>Reads the rule's tenant and says whether the rule is told about what happened in a tenant.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="rules">Reads the tenant the rule belongs to.</param>
    /// <param name="rule">The notification rule.</param>
    /// <param name="tenantId">The tenant whose run, or whose subject, the notification is about.</param>
    /// <param name="logger">The logger a rule of another tenant is written to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>As <see cref="Hears(Guid, Guid)"/>; a failure when the rule's tenant could not be read, so nothing is sent through a rule whose tenant is not known.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<bool>> Hears<TOwner>(
        INotificationRuleConfigurationProvider rules,
        INotificationRuleImplementationConfiguration rule,
        Guid tenantId,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var owner = await rules.TenantOf(rule.Id, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ruleTenantId))
        {
            return owner.PassUp<bool>();
        }

        var hears = Hears(ruleTenantId, tenantId);
        if (!hears)
        {
            RuleNotificationLog<TOwner>.RuleOfAnotherTenant(logger, rule.Name, tenantId);
        }

        return Result<bool>.Succeeded(hears);
    }

    /// <summary>Chooses the rule a name stands for in a run of a tenant.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="rows">The rows of the rules that have the name, of any tenant.</param>
    /// <param name="name">The rule's name.</param>
    /// <param name="tenantId">The tenant of the run.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The Id of the tenant's own rule; without one, of the rule the platform shares; without one, of another tenant's, which then declines; no value when there is no row;
    /// <c>ConfigurationNameAmbiguous</c> when more than one is left.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<Guid> Choose<TOwner>(IReadOnlyList<ConfigurationRow> rows, string name, Guid tenantId, ILogger<TOwner> logger)
    {
        var candidates = rows.Where(row => row.Identifier(TenantColumn) == tenantId).ToList();
        if (candidates.Count == 0)
        {
            candidates = [.. rows.Where(row => row.Identifier(TenantColumn) is { } owner && Hears(owner, tenantId))];
        }

        if (candidates.Count == 0)
        {
            candidates = [.. rows];
        }

        return candidates.Count switch
        {
            0 => Result<Guid>.NoValue(),
            1 when candidates[0].Identifier(IdColumn) is { } id => Result<Guid>.Succeeded(id),
            _ => Failure.From(
                ServicesResultCodes.ByName("ConfigurationNameAmbiguous"),
                logger,
                ResultDetails.Create("type", nameof(INotificationRuleImplementationConfiguration), "name", name, "count", candidates.Count)
                    .With("ids", string.Join(", ", candidates.Select(row => row.Identifier(IdColumn)?.ToString("D", CultureInfo.InvariantCulture))))),
        };
    }
}

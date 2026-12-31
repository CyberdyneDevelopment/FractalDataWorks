using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// The default <see cref="IUnrecordedContainerPolicy"/> (FDW-7988): the setting <c>UnrecordedContainersInRuns</c> as it stands for a tenant, else the value
/// <see cref="UnrecordedContainerOption"/> declares, which a host overrides at registration.
/// </summary>
/// <remarks>
/// <para>
/// Why a singleton that reads the server and tenant setting providers itself, and not <see cref="IInheritedSettings"/> or the effective settings provider: the
/// data store provider that asks is a singleton, so a scoped service would need a scope opened per read, and the effective settings provider answers a read
/// that failed as "not set" (FDW-8119). The rule of the two levels is <see cref="InForceValue"/>, the one <see cref="InheritedSettings"/> uses.
/// </para>
/// <para>
/// A read that fails is a failure and never the declared value, a cancel is passed up, a value that is neither choice is refused, and a setting whose record
/// exists without its value row is refused (as FDW-8053 found for the join setting). Only a read that succeeds and finds no record, or an inactive row, takes the
/// declared value: a tenant's row counts only once the platform states the setting, as for every inherited setting.
/// </para>
/// <para>
/// It reads as the identity in force, with no elevation: the caller at the start of a run, the run's own identity in it. A platform row stored under the
/// global tenant is read by every identified caller through the shared-rows branch of the tenant filter; a platform row stored under a named tenant (FDW-8232)
/// is read only in that tenant.
/// </para>
/// </remarks>
public sealed class UnrecordedContainerPolicy : IUnrecordedContainerPolicy
{
    private const string SettingName = SettingDefinitions.UnrecordedContainersInRuns;
    private const string SourceSetting = "the settings rows";
    private const string SourceDeclared = "the declared default";

    private readonly IServerSettingConfigurationProvider _server;
    private readonly ITenantSettingConfigurationProvider _tenants;
    private readonly ILogger<UnrecordedContainerPolicy> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnrecordedContainerPolicy"/> class.</summary>
    /// <param name="server">The platform's settings.</param>
    /// <param name="tenants">The tenants' settings.</param>
    /// <param name="logger">The logger.</param>
    public UnrecordedContainerPolicy(
        IServerSettingConfigurationProvider server, ITenantSettingConfigurationProvider tenants, ILogger<UnrecordedContainerPolicy>? logger = null)
    {
        _server = server;
        _tenants = tenants;
        _logger = logger ?? NullLogger<UnrecordedContainerPolicy>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Allows(Guid? tenantId, CancellationToken cancellationToken = default)
    {
        var platform = await PlatformRow(cancellationToken).ConfigureAwait(false);
        if (!platform.HasSucceeded(out var platformValue))
        {
            return platform.PassUp<bool>();
        }

        if (platformValue is not { IsActive: true } server)
        {
            return Declared();
        }

        if (server.IsLocked || tenantId is not { } tenant)
        {
            return Chosen(server.SettingValue);
        }

        var tenants = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        if (tenants.IsCancelled) return tenants.PassUp<bool>();

        if (!tenants.HasSucceeded(out var tenantsValue) || tenantsValue is not { } tenantRows)
        {
            return Unread(tenants, cancellationToken);
        }

        return Chosen(InForceValue.Of(server, tenantRows.FirstOrDefault(row => row.TenantId == tenant && Same(row.SettingName) && row.IsActive)).Value);
    }

    // The platform's row of the setting: its domain record first, then the member (FDW-8053). No record is a setting the platform does not state, answered as
    // a success that holds nothing; a record whose member is missing is a broken row, never a setting nobody stated; a read that fails is a failure.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IServerSettingImplementationConfiguration?>> PlatformRow(CancellationToken cancellationToken)
    {
        var records = await _server.Get(Named(), cancellationToken).ConfigureAwait(false);
        if (records.IsCancelled) return records.PassUp<IServerSettingImplementationConfiguration?>();

        if (!records.HasSucceeded(out var recordsValue) || recordsValue is not { } page)
        {
            return Unread(records, cancellationToken).PassUp<IServerSettingImplementationConfiguration?>();
        }

        var found = await page.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (page.Outcome.IsCancelled) return page.Outcome.PassUp<IServerSettingImplementationConfiguration?>();

        if (page.Outcome.IsFailure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return page.Outcome.Caused(UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.SettingUnread(_logger, SettingName, page.Outcome.FailureReason().Message))
                .PassUp<IServerSettingImplementationConfiguration?>();
        }

        if (found.Count == 0)
        {
            return Result<IServerSettingImplementationConfiguration?>.NoValue();
        }

        var row = await _server.Get(SettingName, cancellationToken).ConfigureAwait(false);
        if (row.IsCancelled) return row.PassUp<IServerSettingImplementationConfiguration?>();

        if (!row.HasSucceeded(out var rowValue))
        {
            return Unread(row, cancellationToken).PassUp<IServerSettingImplementationConfiguration?>();
        }

        return rowValue is { } member
            ? Result<IServerSettingImplementationConfiguration?>.Succeeded(member)
            : Failure.From(UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.SettingRowIncomplete(_logger, SettingName));
    }

    // The domain records that carry the setting's name: current rows only, which is what a domain query reads.
    private static DomainQuery Named() => new(
        new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(IServerSettingImplementationConfiguration.Name),
                Operator = FilterOperators.ByName("Equal"),
                Value = SettingName,
            },
        },
        null,
        0,
        1,
        false,
        null);

    private static bool Same(string name) => string.Equals(name, SettingName, StringComparison.OrdinalIgnoreCase);

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private Result<bool> Unread<T>(Result<T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return read.Caused(UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.SettingUnread(_logger, SettingName, read.NoValueReason().Message)).WithoutValue().PassUp<bool>();
    }

    [ReturnsResultCodes(22962)]
    private Result<bool> Chosen(string value)
    {
        if (string.Equals(value, UnrecordedContainerOption.Allowed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, UnrecordedContainerOption.Refused, StringComparison.OrdinalIgnoreCase))
        {
            UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.Resolved(_logger, value, SourceSetting);
            return Result<bool>.Succeeded(string.Equals(value, UnrecordedContainerOption.Allowed, StringComparison.OrdinalIgnoreCase));
        }

        return Failure.From(UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.SettingUnknown(
            _logger, SettingName, value, UnrecordedContainerOption.Allowed, UnrecordedContainerOption.Refused));
    }

    [ReturnsResultCodes(22962, 92963)]
    private Result<bool> Declared()
    {
        if (ServiceTypeDefaults.TryResolve(UnrecordedContainerOption.Instance, UnrecordedContainerOption.UnrecordedContainersInRuns, out var declared)
            && declared is string value)
        {
            UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.Resolved(_logger, value, SourceDeclared);
            return Chosen(value);
        }

        return Failure.From(UnrecordedContainerSettingLog<UnrecordedContainerPolicy>.SettingNotDeclared(_logger, SettingName));
    }
}

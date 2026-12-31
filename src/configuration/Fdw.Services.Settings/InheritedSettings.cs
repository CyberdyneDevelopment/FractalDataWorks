using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// Reads and writes the settings that inherit down the platform, tenant and organization tree and can be locked from above (FDW-1579).
/// </summary>
/// <remarks>
/// The platform's value is the <c>ServerSetting</c> row, a tenant's the <c>TenantSetting</c> row and an organization's the
/// <c>OrganizationSetting</c> row, so a value set through the older settings endpoints is the same value seen here. Walking down from the
/// platform, a level's value applies unless a level above it holds a lock; the first lock found governs every level below it.
/// </remarks>
public sealed class InheritedSettings : IInheritedSettings
{
    private readonly IServerSettingConfigurationProvider _server;
    private readonly ITenantSettingConfigurationProvider _tenants;
    private readonly IOrganizationSettingConfigurationProvider _organizations;
    private readonly IOrganizationScope _scope;
    private readonly IDescriptionReader _reader;
    private readonly ILogger<InheritedSettings> _logger;

    /// <summary>Initializes a new instance of the <see cref="InheritedSettings"/> class.</summary>
    /// <param name="server">Reads and writes the platform's settings.</param>
    /// <param name="tenants">Reads and writes the tenants' values.</param>
    /// <param name="organizations">Reads and writes the organizations' values.</param>
    /// <param name="scope">Finds an organization's tenant, and checks the caller's right at the organization's scope.</param>
    /// <param name="reader">Reads the descriptions of the settings an answer shows, once for the answer (FDW-6208): the server setting provider never fills them on load.</param>
    /// <param name="logger">The logger.</param>
    public InheritedSettings(
        IServerSettingConfigurationProvider server,
        ITenantSettingConfigurationProvider tenants,
        IOrganizationSettingConfigurationProvider organizations,
        IOrganizationScope scope,
        IDescriptionReader reader,
        ILogger<InheritedSettings>? logger)
    {
        _server = server;
        _tenants = tenants;
        _organizations = organizations;
        _scope = scope;
        _reader = reader;
        _logger = logger ?? NullLogger<InheritedSettings>.Instance;
    }

    // The rows that can matter to one scope and the settings asked for, read once so every setting is judged against the same state.
    private sealed record Layers(
        Guid? TenantId,
        Guid? OrganizationId,
        IReadOnlyList<IServerSettingImplementationConfiguration> Server,
        IReadOnlyList<ITenantSettingImplementationConfiguration> Tenant,
        IReadOnlyList<IOrganizationSettingImplementationConfiguration> Organization);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EffectiveSetting>>> List(SettingScope scope, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, null, cancellationToken).ConfigureAwait(false);
        return !loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } layers
            ? loaded.PassUp<IReadOnlyList<EffectiveSetting>>()
            : await Described(layers, [.. layers.Server.Where(row => row.IsActive).Select(row => Resolve(layers, row.Name)).OfType<EffectiveSetting>()], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EffectiveSetting>> Get(SettingScope scope, string settingName, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, [settingName], cancellationToken).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } layers)
        {
            return loaded.PassUp<EffectiveSetting>();
        }

        var broken = await BrokenRecord(layers, settingName, cancellationToken).ConfigureAwait(false);
        if (!broken.IsSuccess)
        {
            return broken.PassUp<EffectiveSetting>();
        }

        var view = ViewOf(layers, settingName);
        if (!view.HasSucceeded(out var viewValue) || viewValue is not { } found)
        {
            return view;
        }

        var described = await Described(layers, [found], cancellationToken).ConfigureAwait(false);
        return !described.HasSucceeded(out var describedValue) || describedValue is not { } shown
            ? described.PassUp<EffectiveSetting>()
            : Result<EffectiveSetting>.Succeeded(shown[0]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EffectiveSetting>>> InForce(
        SettingScope scope, IReadOnlyCollection<string> settingNames, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, settingNames, cancellationToken).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } layers)
        {
            return loaded.PassUp<IReadOnlyList<EffectiveSetting>>();
        }

        // A setting named that has no value row at a level it reaches is a broken record, which is no setting nobody stated (FDW-8119).
        var broken = await BrokenRecord(layers, settingNames, cancellationToken).ConfigureAwait(false);
        if (!broken.IsSuccess)
        {
            return broken.PassUp<IReadOnlyList<EffectiveSetting>>();
        }

        return Result<IReadOnlyList<EffectiveSetting>>.Succeeded([.. settingNames.Select(name => Resolve(layers, name)).OfType<EffectiveSetting>()]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EffectiveSetting>> Set(
        SettingScope scope, string settingName, string value, bool locked, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Write, [settingName], cancellationToken).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } layers)
        {
            return loaded.PassUp<EffectiveSetting>();
        }

        var broken = await BrokenRecord(layers, settingName, cancellationToken).ConfigureAwait(false);
        if (!broken.IsSuccess)
        {
            return broken.PassUp<EffectiveSetting>();
        }

        var refused = Guard(scope, layers, settingName, locked);
        if (refused is not null)
        {
            return Failure.From(refused);
        }

        var written = await Write(scope, layers, settingName, value, locked, cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
        {
            return written.PassUp<EffectiveSetting>();
        }

        InheritedSettingsLog<InheritedSettings>.SettingSet(_logger, settingName, scope.Level, locked);
        return await Get(scope, settingName, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EffectiveSetting>> Lift(SettingScope scope, string settingName, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Write, [settingName], cancellationToken).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } layers)
        {
            return loaded.PassUp<EffectiveSetting>();
        }

        var lifted = await Unlock(scope, layers, settingName, cancellationToken).ConfigureAwait(false);
        if (!lifted.IsSuccess)
        {
            return lifted.PassUp<EffectiveSetting>();
        }

        InheritedSettingsLog<InheritedSettings>.LockLifted(_logger, settingName, scope.Level);
        return await Get(scope, settingName, cancellationToken).ConfigureAwait(false);
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // Walks down from the platform: a level's value applies unless a level above holds a lock, and the first lock found is the one in force.
    private static EffectiveSetting? Resolve(Layers layers, string settingName)
    {
        var server = layers.Server.FirstOrDefault(row => Same(row.Name, settingName) && row.IsActive);
        if (server is null)
        {
            return null;
        }

        var (value, setAt, lockedAt) = InForceValue.Of(server, layers.Tenant.FirstOrDefault(row => Same(row.SettingName, settingName) && row.IsActive));

        var organization = lockedAt is null ? layers.Organization.FirstOrDefault(row => Same(row.SettingName, settingName) && row.IsActive) : null;
        if (organization is not null)
        {
            value = organization.SettingValue;
            setAt = SettingScope.OrganizationLevel;
        }

        // The row carries no text: the server setting provider never fills a description on load, and Described reads it once for the answer.
        return new EffectiveSetting(server.Name, server.DataType, null, value, setAt, lockedAt);
    }

    // Each setting's description, read once for the whole answer (FDW-6208); a read that fails fails the answer, and no text stands in for the one it could not read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EffectiveSetting>>> Described(Layers layers, IReadOnlyList<EffectiveSetting> views, CancellationToken cancellationToken)
    {
        var read = await _reader.ReadMany(
            ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, [.. views.Select(view => ServerRowId(layers, view.Name))], cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } texts
            ? read.PassUp<IReadOnlyList<EffectiveSetting>>()
            : Result<IReadOnlyList<EffectiveSetting>>.Succeeded([.. views.Select(view => texts.TryGetValue(ServerRowId(layers, view.Name), out var entry) ? view with { Description = entry.Text } : view)]);
    }
    private static Guid ServerRowId(Layers layers, string settingName) => layers.Server.First(row => Same(row.Name, settingName)).Id;

    // A record of the setting at a level the scope reaches that has no value row: the member read leaves such a record out, so it would read as a setting nobody
    // stated. Asked only where no member row of the name was read, so a setting that is stated costs nothing (FDW-8119).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> BrokenRecord(Layers layers, string settingName, CancellationToken cancellationToken) => BrokenRecord(layers, [settingName], cancellationToken);

    // One read for each level, for all the names together. The first name that has a broken record is the one that is said, at the highest level it is broken at.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> BrokenRecord(Layers layers, IReadOnlyCollection<string> settingNames, CancellationToken cancellationToken)
    {
        var levels = new (IDomainRecordProvider<DomainConfiguration> Records, string? Owner, IEnumerable<string> Stated)[]
        {
            (_server, null, layers.Server.Select(row => row.Name)),
            (_tenants, OwnerOf(layers.TenantId), layers.Tenant.Select(row => row.SettingName)),
            (_organizations, OwnerOf(layers.OrganizationId), layers.Organization.Select(row => row.SettingName)),
        };
        var broken = new List<(string RecordName, string SettingName)>();
        foreach (var (records, owner, stated) in levels.Where(level => level.Owner is not null || ReferenceEquals(level.Records, _server)))
        {
            var held = stated.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = settingNames.Where(name => !held.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => (RecordName: string.Concat(owner, name), SettingName: name)).ToList();
            var existing = await SettingRecords.Existing(records, [.. missing.Select(name => name.RecordName)], cancellationToken).ConfigureAwait(false);
            if (!existing.HasSucceeded(out var found) || found is null)
            {
                return existing.PassUp();
            }

            broken.AddRange(missing.Where(name => found.Contains(name.RecordName)));
        }

        // Why ordered by the setting: the levels were read one after another, and the answer names the first setting asked for that is broken.
        return settingNames.Select(name => broken.FirstOrDefault(record => Same(record.SettingName, name)).RecordName).FirstOrDefault(name => name is not null) is { } first
            ? Failure.From(SettingsLog<InheritedSettings>.SettingRecordWithoutValue(_logger, first))
            : Result.Succeeded();
    }

    // What the record names of an owner's settings start with (SettingRecords), or null for a scope that reaches no such owner.
    private static string? OwnerOf(Guid? id) => id is { } owner ? string.Concat(owner.ToString("D", CultureInfo.InvariantCulture), "/") : null;

    [ReturnsResultCodes(32900)]
    private Result<EffectiveSetting> ViewOf(Layers layers, string settingName)
    {
        var view = Resolve(layers, settingName);
        return view is null
            ? Failure.From(SwitchedOff(layers, settingName) ?? InheritedSettingsLog<InheritedSettings>.SettingNotFound(_logger, settingName))
            : Result<EffectiveSetting>.Succeeded(view);
    }

    // The refusal for a setting whose platform record exists and is switched off, or null. Nothing of it is in force, so it is neither answered as a
    // setting that does not exist nor written: the record is made active first, by whoever states that it should be (FDW-8356).
    [ReturnsResultCodes(42902)]
    private IGenericMessage? SwitchedOff(Layers layers, string settingName)
        => layers.Server.FirstOrDefault(row => Same(row.Name, settingName)) is { IsActive: false }
            ? InheritedSettingsLog<InheritedSettings>.SettingSwitchedOff(_logger, settingName)
            : null;

    // The level above the scope that holds a lock on the setting, or null when none does.
    private static string? LockedAbove(SettingScope scope, Layers layers, string settingName)
    {
        if (string.Equals(scope.Level, SettingScope.PlatformLevel, StringComparison.Ordinal))
        {
            return null;
        }

        if (layers.Server.Any(row => Same(row.Name, settingName) && row.IsActive && row.IsLocked))
        {
            return SettingScope.PlatformLevel;
        }

        return string.Equals(scope.Level, SettingScope.OrganizationLevel, StringComparison.Ordinal)
            && layers.Tenant.Any(row => Same(row.SettingName, settingName) && row.IsActive && row.IsLocked)
                ? SettingScope.TenantLevel
                : null;
    }

    // The refusal for a write the rules do not allow, or null when it may go ahead.
    [ReturnsResultCodes(22900, 32900, 42900, 42902)]
    private IGenericMessage? Guard(SettingScope scope, Layers layers, string settingName, bool locked)
    {
        if (string.Equals(scope.Level, SettingScope.OrganizationLevel, StringComparison.Ordinal) && locked)
        {
            return InheritedSettingsLog<InheritedSettings>.OrganizationCannotLock(_logger, settingName);
        }

        if (SwitchedOff(layers, settingName) is { } switchedOff)
        {
            return switchedOff;
        }

        if (!string.Equals(scope.Level, SettingScope.PlatformLevel, StringComparison.Ordinal) && Resolve(layers, settingName) is null)
        {
            return InheritedSettingsLog<InheritedSettings>.SettingNotFound(_logger, settingName);
        }

        return LockedAbove(scope, layers, settingName) is { } lockedAt
            ? InheritedSettingsLog<InheritedSettings>.SettingLocked(_logger, settingName, scope.Level, lockedAt)
            : null;
    }

    // With no setting named every row of the three levels is read, which a list answers from. With settings named only their rows are read (FDW-10475).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Layers>> Load(
        SettingScope scope, string organizationRight, IReadOnlyCollection<string>? settingNames, CancellationToken cancellationToken)
    {
        var tenantId = scope.TenantId;
        if (scope.OrganizationId is { } organizationId)
        {
            var found = await _scope.TenantOf(organizationRight, organizationId, cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
            {
                return found.PassUp<Layers>();
            }

            tenantId = foundValue;
        }

        IReadOnlyList<string>? named = settingNames is null ? null : [.. settingNames.Distinct(StringComparer.OrdinalIgnoreCase)];

        var server = await PlatformRows(named, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (server.IsCancelled)
            return server.PassUp<Layers>();

        if (!server.HasSucceeded(out var serverValue) || serverValue is null)
        {
            return server.Caused(InheritedSettingsLog<InheritedSettings>.ReadFailed(_logger, "The platform settings", server.CurrentMessage)).PassUp<Layers>();
        }

        var tenants = await TenantRows(tenantId, named, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (tenants.IsCancelled)
            return tenants.PassUp<Layers>();

        if (!tenants.HasSucceeded(out var tenantsValue) || tenantsValue is null)
        {
            return tenants.Caused(InheritedSettingsLog<InheritedSettings>.ReadFailed(_logger, "The tenant settings", tenants.CurrentMessage)).PassUp<Layers>();
        }

        var organizations = await OrganizationRows(scope.OrganizationId, named, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (organizations.IsCancelled)
            return organizations.PassUp<Layers>();

        if (!organizations.HasSucceeded(out var organizationsValue) || organizationsValue is null)
        {
            return organizations.Caused(InheritedSettingsLog<InheritedSettings>.ReadFailed(_logger, "The organization settings", organizations.CurrentMessage)).PassUp<Layers>();
        }

        return Result<Layers>.Succeeded(Narrow(tenantId, scope.OrganizationId, serverValue, tenantsValue, organizationsValue));
    }

    // Every platform row, or those of the named settings. A name with no row is left out, as it is from the whole list.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IServerSettingImplementationConfiguration>>> PlatformRows(
        IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return await _server.Get(cancellationToken).ConfigureAwait(false);
        }

        if (settingNames.Count == 0)
        {
            return Result<IReadOnlyList<IServerSettingImplementationConfiguration>>.Succeeded([]);
        }

        // All of them in one read, whatever their number (FDW-10475). A read that fails is made again name by name, which keeps the failure of the setting that has one.
        var together = await _server.ReadEvery(SettingRecords.Named(settingNames), null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        if (together.IsSuccess || together.IsCancelled)
        {
            return together;
        }

        // The reads below give the answer, with the failure of the setting that has one.
        together.LogAndEnd(reason => SettingsLog<InheritedSettings>.SettingsNotReadTogether(_logger, settingNames.Count, reason.Message));
        List<IServerSettingImplementationConfiguration> rows = [];
        foreach (var name in settingNames)
        {
            var read = await _server.Get(name, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var row))
            {
                return read.PassUp<IReadOnlyList<IServerSettingImplementationConfiguration>>();
            }

            if (row is not null)
            {
                rows.Add(row);
            }
        }

        return Result<IReadOnlyList<IServerSettingImplementationConfiguration>>.Succeeded(rows);
    }

    // Every tenant row, or the tenant's own rows of the named settings; a scope that reaches no tenant reads none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>> TenantRows(
        Guid? tenantId, IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return _tenants.Get(cancellationToken);
        }

        return tenantId is { } id && settingNames.Count > 0
            ? SettingRecords.HoldingTogether(
                _tenants, _tenants, _tenants,
                [
                    SettingRecords.Equal(nameof(ITenantSettingImplementationConfiguration.TenantId), id),
                    Named(nameof(ITenantSettingImplementationConfiguration.SettingName), settingNames),
                ],
                settingNames.Count, _logger, cancellationToken)
            : Task.FromResult(Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded([]));
    }

    // Every organization row, or the organization's own rows of the named settings; a scope that reaches no organization reads none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>> OrganizationRows(
        Guid? organizationId, IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return _organizations.Get(cancellationToken);
        }

        return organizationId is { } id && settingNames.Count > 0
            ? SettingRecords.HoldingTogether(
                _organizations, _organizations, _organizations,
                [
                    SettingRecords.Equal(nameof(IOrganizationSettingImplementationConfiguration.OrganizationId), id),
                    Named(nameof(IOrganizationSettingImplementationConfiguration.SettingName), settingNames),
                ],
                settingNames.Count, _logger, cancellationToken)
            : Task.FromResult(Result<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Succeeded([]));
    }

    private static FilterCondition Named(string field, IReadOnlyList<string> settingNames)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("In"), Value = settingNames.Cast<object?>().ToList() };

    // Keeps only the tenant's and the organization's own rows; the platform's apply to everyone.
    private static Layers Narrow(
        Guid? tenantId,
        Guid? organizationId,
        IReadOnlyList<IServerSettingImplementationConfiguration> server,
        IReadOnlyList<ITenantSettingImplementationConfiguration> tenants,
        IReadOnlyList<IOrganizationSettingImplementationConfiguration> organizations)
        => new(
            tenantId,
            organizationId,
            server,
            [.. tenants.Where(row => tenantId is { } id && row.TenantId == id)],
            [.. organizations.Where(row => organizationId is { } id && row.OrganizationId == id)]);

    // Writes the value at the scope's level: success, the refusal, or the write's own result passed up whole, so a cancel stays cancelled (FDW-6830).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Write(SettingScope scope, Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
        => scope.Level switch
        {
            SettingScope.PlatformLevel => WritePlatform(layers, settingName, value, locked, cancellationToken),
            SettingScope.TenantLevel => WriteTenant(layers, settingName, value, locked, cancellationToken),
            _ => WriteOrganization(layers, settingName, value, cancellationToken),
        };

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WritePlatform(Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
    {
        var row = layers.Server.FirstOrDefault(existing => Same(existing.Name, settingName));
        if (row is null)
        {
            if (!SettingDefinitions.TryGet(settingName, out var definition))
            {
                return Failure.From(InheritedSettingsLog<InheritedSettings>.SettingNotFound(_logger, settingName));
            }

            row = new ServerSettingImplementationConfiguration
            {
                Name = settingName,
                DataType = definition.DataType,
                IsActive = true,
            };
        }

        row.SettingValue = value;
        row.IsLocked = locked;
        var saved = await _server.Save(row, "ServerSetting", "ServerSetting", row.Name, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? Result.Succeeded() : saved.Caused(WriteRefusal($"The platform value of '{settingName}'", saved));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WriteTenant(Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
    {
        if (layers.TenantId is not { } tenantId)
        {
            return Failure.From(InheritedSettingsLog<InheritedSettings>.ScopeIncomplete(_logger, SettingScope.TenantLevel, "tenant"));
        }

        var row = layers.Tenant.FirstOrDefault(existing => Same(existing.SettingName, settingName));
        if (row is null)
        {
            row = new TenantSettingImplementationConfiguration
            {
                Name = $"{tenantId}/{settingName}",
                TenantId = tenantId,
                SettingName = settingName,
            };
        }

        row.SettingValue = value;
        row.IsActive = true;
        row.IsLocked = locked;
        var saved = await _tenants.Save(row, "TenantSetting", "TenantSetting", row.Name, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? Result.Succeeded() : saved.Caused(WriteRefusal($"The tenant value of '{settingName}'", saved));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WriteOrganization(Layers layers, string settingName, string value, CancellationToken cancellationToken)
    {
        if (layers.TenantId is not { } tenantId || layers.OrganizationId is not { } organizationId)
        {
            return Failure.From(InheritedSettingsLog<InheritedSettings>.ScopeIncomplete(_logger, SettingScope.OrganizationLevel, "organization"));
        }

        var row = layers.Organization.FirstOrDefault(existing => Same(existing.SettingName, settingName));
        if (row is null)
        {
            row = new OrganizationSettingImplementationConfiguration
            {
                Name = $"{organizationId}/{settingName}",
                TenantId = tenantId,
                OrganizationId = organizationId,
                SettingName = settingName,
            };
        }

        row.SettingValue = value;
        row.IsActive = true;
        var saved = await _organizations.Save(row, "OrganizationSetting", "OrganizationSetting", row.Name, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? Result.Succeeded() : saved.Caused(WriteRefusal($"The organization value of '{settingName}'", saved));
    }

    // The refusal of a write that failed: a value or a name the caller sent that validation refused is the caller's to fix (400); any other failure is the store's (502).
    [ReturnsResultCodes(22902, 72901)]
    private IGenericMessage WriteRefusal(string what, Result saved)
        => ReferenceEquals(FailureCategory.Of(saved), ResultCategories.Validation)
            ? InheritedSettingsLog<InheritedSettings>.WriteRefused(_logger, what, saved.CurrentMessage)
            : InheritedSettingsLog<InheritedSettings>.WriteFailed(_logger, what, saved.CurrentMessage);

    // Clears the lock a platform or tenant level holds: success, the refusal if there was none to clear, or the write's own result passed up whole (FDW-6830).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Unlock(SettingScope scope, Layers layers, string settingName, CancellationToken cancellationToken)
    {
        if (SwitchedOff(layers, settingName) is { } switchedOff)
        {
            return Failure.From(switchedOff);
        }

        if (string.Equals(scope.Level, SettingScope.PlatformLevel, StringComparison.Ordinal))
        {
            var server = layers.Server.FirstOrDefault(row => Same(row.Name, settingName) && row.IsLocked);
            if (server is null)
            {
                return Failure.From(InheritedSettingsLog<InheritedSettings>.NotLocked(_logger, settingName, scope.Level));
            }

            server.IsLocked = false;
            var savedServer = await _server.Update(server, "ServerSetting", "ServerSetting", server.Name, cancellationToken).ConfigureAwait(false);
            return savedServer.IsSuccess ? Result.Succeeded() : savedServer.Caused(WriteRefusal($"The platform value of '{settingName}'", savedServer));
        }

        var tenant = string.Equals(scope.Level, SettingScope.TenantLevel, StringComparison.Ordinal)
            ? layers.Tenant.FirstOrDefault(row => Same(row.SettingName, settingName) && row.IsLocked)
            : null;
        if (tenant is null)
        {
            return Failure.From(InheritedSettingsLog<InheritedSettings>.NotLocked(_logger, settingName, scope.Level));
        }

        tenant.IsLocked = false;
        var savedTenant = await _tenants.Update(tenant, "TenantSetting", "TenantSetting", tenant.Name, cancellationToken).ConfigureAwait(false);
        return savedTenant.IsSuccess ? Result.Succeeded() : savedTenant.Caused(WriteRefusal($"The tenant value of '{settingName}'", savedTenant));
    }
}

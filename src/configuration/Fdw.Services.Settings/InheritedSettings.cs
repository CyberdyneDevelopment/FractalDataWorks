using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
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
    public async Task<IGenericResult<IReadOnlyList<EffectiveSetting>>> List(SettingScope scope, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, null, cancellationToken).ConfigureAwait(false);
        return loaded.IsFailure || loaded.Value is not { } layers
            ? loaded.ToNewResult<IReadOnlyList<EffectiveSetting>>()
            : await Described(layers, [.. layers.Server.Where(row => row.IsActive).Select(row => Resolve(layers, row.Name)).OfType<EffectiveSetting>()], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<EffectiveSetting>> Get(SettingScope scope, string settingName, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, [settingName], cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure || loaded.Value is not { } layers)
        {
            return loaded.ToNewResult<EffectiveSetting>();
        }

        var broken = await BrokenRecord(layers, settingName, cancellationToken).ConfigureAwait(false);
        if (broken.IsFailure)
        {
            return broken.ToNewResult<EffectiveSetting>();
        }

        var view = ViewOf(layers, settingName);
        if (view.IsFailure || view.Value is not { } found)
        {
            return view;
        }

        var described = await Described(layers, [found], cancellationToken).ConfigureAwait(false);
        return described.IsFailure || described.Value is not { } shown
            ? described.ToNewResult<EffectiveSetting>()
            : GenericResult<EffectiveSetting>.Success(shown[0]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<EffectiveSetting>>> InForce(
        SettingScope scope, IReadOnlyCollection<string> settingNames, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Read, settingNames, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure || loaded.Value is not { } layers)
        {
            return loaded.ToNewResult<IReadOnlyList<EffectiveSetting>>();
        }

        // A setting named that has no value row at a level it reaches is a broken record, which is no setting nobody stated (FDW-8119).
        foreach (var name in settingNames)
        {
            var broken = await BrokenRecord(layers, name, cancellationToken).ConfigureAwait(false);
            if (broken.IsFailure)
            {
                return broken.ToNewResult<IReadOnlyList<EffectiveSetting>>();
            }
        }

        return GenericResult<IReadOnlyList<EffectiveSetting>>.Success([.. settingNames.Select(name => Resolve(layers, name)).OfType<EffectiveSetting>()]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<EffectiveSetting>> Set(
        SettingScope scope, string settingName, string value, bool locked, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Write, [settingName], cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure || loaded.Value is not { } layers)
        {
            return loaded.ToNewResult<EffectiveSetting>();
        }

        var broken = await BrokenRecord(layers, settingName, cancellationToken).ConfigureAwait(false);
        if (broken.IsFailure)
        {
            return broken.ToNewResult<EffectiveSetting>();
        }

        var refused = Guard(scope, layers, settingName, locked);
        if (refused is not null)
        {
            return GenericResult<EffectiveSetting>.Failure(refused);
        }

        var written = await Write(scope, layers, settingName, value, locked, cancellationToken).ConfigureAwait(false);
        if (written is not null)
        {
            return GenericResult<EffectiveSetting>.Failure(written);
        }

        InheritedSettingsLog.SettingSet(_logger, settingName, scope.Level, locked);
        return await Get(scope, settingName, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<EffectiveSetting>> Lift(SettingScope scope, string settingName, CancellationToken cancellationToken = default)
    {
        var loaded = await Load(scope, OrganizationRights.Write, [settingName], cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure || loaded.Value is not { } layers)
        {
            return loaded.ToNewResult<EffectiveSetting>();
        }

        var lifted = await Unlock(scope, layers, settingName, cancellationToken).ConfigureAwait(false);
        if (lifted is not null)
        {
            return GenericResult<EffectiveSetting>.Failure(lifted);
        }

        InheritedSettingsLog.LockLifted(_logger, settingName, scope.Level);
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
    private async Task<IGenericResult<IReadOnlyList<EffectiveSetting>>> Described(Layers layers, IReadOnlyList<EffectiveSetting> views, CancellationToken cancellationToken)
    {
        var read = await _reader.ReadMany(
            ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, [.. views.Select(view => ServerRowId(layers, view.Name))], cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } texts
            ? read.ToNewResult<IReadOnlyList<EffectiveSetting>>()
            : GenericResult<IReadOnlyList<EffectiveSetting>>.Success(
                [.. views.Select(view => texts.TryGetValue(ServerRowId(layers, view.Name), out var entry) ? view with { Description = entry.Text } : view)]);
    }

    private static Guid ServerRowId(Layers layers, string settingName) => layers.Server.First(row => Same(row.Name, settingName)).Id;

    // A record of the setting at a level the scope reaches that has no value row: the member read leaves such a record out, so it would read as a setting nobody
    // stated. Asked only where no member row of the name was read, so a setting that is stated costs nothing (FDW-8119).
    private async Task<IGenericResult> BrokenRecord(Layers layers, string settingName, CancellationToken cancellationToken)
    {
        if (!layers.Server.Any(row => Same(row.Name, settingName)))
        {
            var server = await SettingRecords.RequireNone(_server, settingName, _logger, cancellationToken).ConfigureAwait(false);
            if (server.IsFailure)
            {
                return server;
            }
        }

        if (layers.TenantId is { } tenantId && !layers.Tenant.Any(row => Same(row.SettingName, settingName)))
        {
            var tenant = await SettingRecords.RequireNone(
                _tenants, string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), "/", settingName), _logger, cancellationToken).ConfigureAwait(false);
            if (tenant.IsFailure)
            {
                return tenant;
            }
        }

        return layers.OrganizationId is { } organizationId && !layers.Organization.Any(row => Same(row.SettingName, settingName))
            ? await SettingRecords.RequireNone(
                _organizations, string.Concat(organizationId.ToString("D", CultureInfo.InvariantCulture), "/", settingName), _logger, cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
    }

    private IGenericResult<EffectiveSetting> ViewOf(Layers layers, string settingName)
    {
        var view = Resolve(layers, settingName);
        return view is null
            ? GenericResult<EffectiveSetting>.Failure(SwitchedOff(layers, settingName) ?? InheritedSettingsLog.SettingNotFound(_logger, settingName))
            : GenericResult<EffectiveSetting>.Success(view);
    }

    // The refusal for a setting whose platform record exists and is switched off, or null. Nothing of it is in force, so it is neither answered as a
    // setting that does not exist nor written: the record is made active first, by whoever states that it should be (FDW-8356).
    private IGenericMessage? SwitchedOff(Layers layers, string settingName)
        => layers.Server.FirstOrDefault(row => Same(row.Name, settingName)) is { IsActive: false }
            ? InheritedSettingsLog.SettingSwitchedOff(_logger, settingName)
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
    private IGenericMessage? Guard(SettingScope scope, Layers layers, string settingName, bool locked)
    {
        if (string.Equals(scope.Level, SettingScope.OrganizationLevel, StringComparison.Ordinal) && locked)
        {
            return InheritedSettingsLog.OrganizationCannotLock(_logger, settingName);
        }

        if (SwitchedOff(layers, settingName) is { } switchedOff)
        {
            return switchedOff;
        }

        if (!string.Equals(scope.Level, SettingScope.PlatformLevel, StringComparison.Ordinal) && Resolve(layers, settingName) is null)
        {
            return InheritedSettingsLog.SettingNotFound(_logger, settingName);
        }

        return LockedAbove(scope, layers, settingName) is { } lockedAt
            ? InheritedSettingsLog.SettingLocked(_logger, settingName, scope.Level, lockedAt)
            : null;
    }

    // With no setting named every row of the three levels is read, which a list answers from. With settings named only their rows are read (FDW-10475).
    private async Task<IGenericResult<Layers>> Load(
        SettingScope scope, string organizationRight, IReadOnlyCollection<string>? settingNames, CancellationToken cancellationToken)
    {
        var tenantId = scope.TenantId;
        if (scope.OrganizationId is { } organizationId)
        {
            var found = await _scope.TenantOf(organizationRight, organizationId, cancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return found.ToNewResult<Layers>();
            }

            tenantId = found.Value;
        }

        IReadOnlyList<string>? named = settingNames is null ? null : [.. settingNames.Distinct(StringComparer.OrdinalIgnoreCase)];

        var server = await PlatformRows(named, cancellationToken).ConfigureAwait(false);
        if (!server.IsSuccess || server.Value is null)
        {
            return GenericResult<Layers>.Failure(InheritedSettingsLog.ReadFailed(_logger, "The platform settings", server.CurrentMessage));
        }

        var tenants = await TenantRows(tenantId, named, cancellationToken).ConfigureAwait(false);
        if (!tenants.IsSuccess || tenants.Value is null)
        {
            return GenericResult<Layers>.Failure(InheritedSettingsLog.ReadFailed(_logger, "The tenant settings", tenants.CurrentMessage));
        }

        var organizations = await OrganizationRows(scope.OrganizationId, named, cancellationToken).ConfigureAwait(false);
        if (!organizations.IsSuccess || organizations.Value is null)
        {
            return GenericResult<Layers>.Failure(InheritedSettingsLog.ReadFailed(_logger, "The organization settings", organizations.CurrentMessage));
        }

        return GenericResult<Layers>.Success(Narrow(tenantId, scope.OrganizationId, server.Value, tenants.Value, organizations.Value));
    }

    // Every platform row, or those of the named settings, each read by its name. A name with no row is left out, as it is from the whole list.
    private async Task<IGenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>> PlatformRows(
        IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return await _server.Get(cancellationToken).ConfigureAwait(false);
        }

        List<IServerSettingImplementationConfiguration> rows = [];
        foreach (var name in settingNames)
        {
            var read = await _server.Get(name, cancellationToken).ConfigureAwait(false);
            if (!read.IsSuccess)
            {
                return read.ToNewResult<IReadOnlyList<IServerSettingImplementationConfiguration>>();
            }

            if (read.Value is { } row)
            {
                rows.Add(row);
            }
        }

        return GenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>.Success(rows);
    }

    // Every tenant row, or the tenant's own rows of the named settings; a scope that reaches no tenant reads none.
    private Task<IGenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>> TenantRows(
        Guid? tenantId, IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return _tenants.Get(cancellationToken);
        }

        return tenantId is { } id && settingNames.Count > 0
            ? SettingRecords.Holding(
                _tenants, _tenants, _tenants,
                [
                    SettingRecords.Equal(nameof(ITenantSettingImplementationConfiguration.TenantId), id),
                    Named(nameof(ITenantSettingImplementationConfiguration.SettingName), settingNames),
                ],
                settingNames.Count, cancellationToken)
            : Task.FromResult(GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success([]));
    }

    // Every organization row, or the organization's own rows of the named settings; a scope that reaches no organization reads none.
    private Task<IGenericResult<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>> OrganizationRows(
        Guid? organizationId, IReadOnlyList<string>? settingNames, CancellationToken cancellationToken)
    {
        if (settingNames is null)
        {
            return _organizations.Get(cancellationToken);
        }

        return organizationId is { } id && settingNames.Count > 0
            ? SettingRecords.Holding(
                _organizations, _organizations, _organizations,
                [
                    SettingRecords.Equal(nameof(IOrganizationSettingImplementationConfiguration.OrganizationId), id),
                    Named(nameof(IOrganizationSettingImplementationConfiguration.SettingName), settingNames),
                ],
                settingNames.Count, cancellationToken)
            : Task.FromResult(GenericResult<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Success([]));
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

    // Writes the value at the scope's level; the refusal if it could not, or null.
    private Task<IGenericMessage?> Write(SettingScope scope, Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
        => scope.Level switch
        {
            SettingScope.PlatformLevel => WritePlatform(layers, settingName, value, locked, cancellationToken),
            SettingScope.TenantLevel => WriteTenant(layers, settingName, value, locked, cancellationToken),
            _ => WriteOrganization(layers, settingName, value, cancellationToken),
        };

    private async Task<IGenericMessage?> WritePlatform(Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
    {
        var row = layers.Server.FirstOrDefault(existing => Same(existing.Name, settingName));
        if (row is null)
        {
            if (!SettingDefinitions.TryGet(settingName, out var definition))
            {
                return InheritedSettingsLog.SettingNotFound(_logger, settingName);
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
        return saved.IsFailure ? WriteRefusal($"The platform value of '{settingName}'", saved) : null;
    }

    private async Task<IGenericMessage?> WriteTenant(Layers layers, string settingName, string value, bool locked, CancellationToken cancellationToken)
    {
        if (layers.TenantId is not { } tenantId)
        {
            return InheritedSettingsLog.ScopeIncomplete(_logger, SettingScope.TenantLevel, "tenant");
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
        return saved.IsFailure ? WriteRefusal($"The tenant value of '{settingName}'", saved) : null;
    }

    private async Task<IGenericMessage?> WriteOrganization(Layers layers, string settingName, string value, CancellationToken cancellationToken)
    {
        if (layers.TenantId is not { } tenantId || layers.OrganizationId is not { } organizationId)
        {
            return InheritedSettingsLog.ScopeIncomplete(_logger, SettingScope.OrganizationLevel, "organization");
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
        return saved.IsFailure ? WriteRefusal($"The organization value of '{settingName}'", saved) : null;
    }

    // The refusal of a write that failed: a value or a name the caller sent that validation refused is the caller's to fix (400); any other failure is the store's (502).
    private IGenericMessage WriteRefusal(string what, IGenericResult saved)
        => ReferenceEquals(FailureCategory.Of(saved), ResultCategories.Validation)
            ? InheritedSettingsLog.WriteRefused(_logger, what, saved.CurrentMessage)
            : InheritedSettingsLog.WriteFailed(_logger, what, saved.CurrentMessage);

    // Clears the lock a platform or tenant level holds; the refusal if there was none to clear, or null.
    private async Task<IGenericMessage?> Unlock(SettingScope scope, Layers layers, string settingName, CancellationToken cancellationToken)
    {
        if (SwitchedOff(layers, settingName) is { } switchedOff)
        {
            return switchedOff;
        }

        if (string.Equals(scope.Level, SettingScope.PlatformLevel, StringComparison.Ordinal))
        {
            var server = layers.Server.FirstOrDefault(row => Same(row.Name, settingName) && row.IsLocked);
            if (server is null)
            {
                return InheritedSettingsLog.NotLocked(_logger, settingName, scope.Level);
            }

            server.IsLocked = false;
            var savedServer = await _server.Update(server, "ServerSetting", "ServerSetting", server.Name, cancellationToken).ConfigureAwait(false);
            return savedServer.IsFailure ? WriteRefusal($"The platform value of '{settingName}'", savedServer) : null;
        }

        var tenant = string.Equals(scope.Level, SettingScope.TenantLevel, StringComparison.Ordinal)
            ? layers.Tenant.FirstOrDefault(row => Same(row.SettingName, settingName) && row.IsLocked)
            : null;
        if (tenant is null)
        {
            return InheritedSettingsLog.NotLocked(_logger, settingName, scope.Level);
        }

        tenant.IsLocked = false;
        var savedTenant = await _tenants.Update(tenant, "TenantSetting", "TenantSetting", tenant.Name, cancellationToken).ConfigureAwait(false);
        return savedTenant.IsFailure ? WriteRefusal($"The tenant value of '{settingName}'", savedTenant) : null;
    }
}

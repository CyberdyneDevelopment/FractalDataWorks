using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Conventions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>Supplies the server setting configuration.</summary>
/// <remarks>
/// A setting's <c>Description</c> is not a column of <c>settings.ServerSettingConfiguration</c> (FDW-6208): it is a row of the descriptions table under the description
/// type <c>ServerSetting</c>, written in the unit of the setting's save and removed with the setting. This provider never fills the text on load: the description language
/// is itself a server setting, so a read that filled it would read the setting it is reading. The endpoint or service that shows a text reads it once for its answer.
/// A record loaded here carries a null text, and saving it unchanged keeps the stored one.
/// </remarks>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class ServerSettingConfigurationProvider
    : DomainConfigurationProviderBase<IServerSettingImplementationConfiguration>,
      IServerSettingConfigurationProvider,
      IConfigurationListSearch,
      IConfigurationWritePreparer<IServerSettingImplementationConfiguration>,
      IConfigurationWriteObserver<IServerSettingImplementationConfiguration>,
      IReferencedConfigurationProvider<IServerSettingImplementationConfiguration>,
      IConfigurationWriteGate<IServerSettingImplementationConfiguration>
{
    private const string OwnType = ServerSettingDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly Lazy<IDescriptionWriter> _writer;
    private readonly Lazy<IDescriptionQueries> _queries;
    private readonly IAuthenticationContextAccessor? _authentication;
    private readonly Lazy<ISystemRoleConfiguration?>? _systemRoles;
    private readonly ILogger<ServerSettingConfigurationProvider> _logger;

    // The language each save in flight will write its text in, resolved before the save's unit opened and keyed by the record the save passes to both steps (FDW-7256).
    private readonly ConditionalWeakTable<IServerSettingImplementationConfiguration, string> _languages = new();

    /// <summary>Initializes a new instance of the <see cref="ServerSettingConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each setting's description in the unit of the setting's save (FDW-6208). Lazy because the description service reads the
    /// description language through the effective settings, which read through this provider (the shape of <c>Lazy&lt;IEffectiveSettingsProvider&gt;</c>, FDW-3284).</param>
    /// <param name="queries">Supplies the condition that searches the list of server settings by their descriptions (FDW-8147); no read of this provider reads a text. Lazy for the reason the writer is: the descriptions service reads the settings this provider supplies.</param>
    /// <param name="authentication">Says who the caller is, so a write is admitted only from the global tenant or a system context for no tenant (FDW-8232).
    /// Without it every write is refused with SETTINGS-60388.</param>
    /// <param name="systemRoles">The host's system roles, which say who administers the platform for a setting only a platform administrator writes
    /// (<see cref="SettingDefinition.PlatformAdministratorOnly"/>); such a write is refused where they are not given. Lazy because they are read through
    /// providers that read settings.</param>
    public ServerSettingConfigurationProvider(
        ILogger<ServerSettingConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        Lazy<IDescriptionWriter> writer,
        Lazy<IDescriptionQueries> queries,
        IAuthenticationContextAccessor? authentication = null,
        Lazy<ISystemRoleConfiguration?>? systemRoles = null)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
        _authentication = authentication;
        _systemRoles = systemRoles;
        _logger = logger ?? NullLogger<ServerSettingConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Resolves the description language BEFORE the unit opens, for a save that states a text or a blank (FDW-7256): the language is read from the very tables this save writes, and a
    /// read on another connection would wait for the save's own uncommitted rows. A language that is not stated fails the save here, with
    /// <c>DescriptionLanguageNotStated</c>, before any unit is open; nothing is written. A save that states no text asks nothing.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Prepare(IServerSettingImplementationConfiguration record, CancellationToken cancellationToken = default)
    {
        if (record.Description is null)
        {
            return Result.Succeeded();
        }

        var language = await _writer.Value.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var stated) || stated is null)
        {
            return language.PassUp();
        }

        _languages.AddOrUpdate(record, stated);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    /// <remarks>A server setting's own text is not read with its row: it is read where it is read today, and only the search reaches it here.</remarks>
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries.Value;

    /// <inheritdoc />
    /// <remarks>
    /// A save that states no text keeps the stored one; a stated blank removes it; a text is written in the language <see cref="Prepare"/> resolved, so nothing here reads a setting.
    /// A save into a unit the caller opened was not prepared and cannot state a text: it fails (<c>SETTINGDESCWRITE-60385</c>) and writes nothing.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IServerSettingImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        if (record.Description is null)
        {
            return Task.FromResult<Result>(Result.Succeeded());
        }

        if (!_languages.TryGetValue(record, out var language))
        {
            return Task.FromResult<Result>(Failure.From(ServerSettingDescriptionLog<ServerSettingConfigurationProvider>.NotPrepared(_logger, record.Name)));
        }

        _languages.Remove(record);
        return _writer.Value.DescribeInWhenStated(language, OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>A setting's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Value.DeleteAbout(OwnType, memberId, unit, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// A server setting is in force for the whole server, so only a caller acting in the global tenant, or a system context working for no tenant,
    /// writes one (FDW-8232). A provider built without the accessor cannot judge the caller and refuses; it never lets a write through unjudged.
    /// A write that leaves a <see cref="SettingDefinition.Required"/> setting inactive or blank is refused (FDW-10803).
    /// </remarks>
    [ReturnsResultCodes(22963, 60388)]
    [ReturnsResultCodeRange(102950, 102951)]
    public Result Admits(IServerSettingImplementationConfiguration record)
    {
        var judged = Judged(record.Name);
        return judged.IsSuccess && (!record.IsActive || string.IsNullOrWhiteSpace(record.SettingValue)) && IsRequired(record.Name)
            ? Failure.From(SettingsLog<ServerSettingConfigurationProvider>.RequiredServerSettingNotInForce(_logger, record.Name))
            : judged;
    }

    /// <inheritdoc/>
    /// <remarks>Judged by the name the id's stored row has, as a write is: a platform-administrator-only setting is removed only by the platform administrator (FDW-9293).
    /// A <see cref="SettingDefinition.Required"/> setting is not removed (FDW-10803).</remarks>
    [ReturnsResultCodes(22963, 60388)]
    [ReturnsResultCodeRange(102950, 102951)]
    public Result AdmitsRemoval(Guid id, string name)
    {
        var judged = Judged(name);
        return judged.IsSuccess && IsRequired(name) ? Failure.From(SettingsLog<ServerSettingConfigurationProvider>.RequiredServerSettingNotInForce(_logger, name)) : judged;
    }

    private static bool IsRequired(string setting) => SettingDefinitions.TryGet(setting, out var definition) && definition.Required;

    [ReturnsResultCodes(60388)]
    [ReturnsResultCodeRange(102950, 102951)]
    private Result Judged(string setting)
    {
        if (_authentication is null)
        {
            return Failure.From(SettingsLog<ServerSettingConfigurationProvider>.ServerSettingWriterUnknown(_logger, setting));
        }

        var caller = _authentication.Current;
        if (!ServerWriters.May(caller))
        {
            return Failure.From(SettingsLog<ServerSettingConfigurationProvider>.ServerSettingWriteNotGlobal(
                _logger, setting, caller?.ActiveTenantId?.ToString() ?? LogPlaceholders.None));
        }

        if (!SettingDefinitions.TryGet(setting, out var definition) || !definition.PlatformAdministratorOnly)
            return Result.Succeeded();

        return _systemRoles?.Value is { } roles && ServerWriters.AdministersPlatform(caller, roles.AdminRoleName)
            ? Result.Succeeded()
            : Failure.From(SettingsLog<ServerSettingConfigurationProvider>.ServerSettingWriteNotPlatformAdministrator(_logger, setting));
    }
}

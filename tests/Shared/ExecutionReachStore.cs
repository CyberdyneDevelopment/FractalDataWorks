using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace Fdw.Tests.Shared;

/// <summary>
/// The server settings and the memberships the execution reach reads, held in memory (FDW-8429): a test states rows and global members and builds
/// the real <c>ExecutionTenantScopes</c> over them, with every shipped value declared off unless the test declares otherwise.
/// </summary>
internal sealed class ExecutionReachStore
{
    private readonly IServerSettingConfigurationProvider _settings;
    private readonly IUserTenantsHeld _memberships;

    /// <summary>Initializes a new instance of the <see cref="ExecutionReachStore"/> class.</summary>
    public ExecutionReachStore()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>();
        settings
            .Setup(s => s.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => Row(name));
        _settings = settings.Object;

        var memberships = new Mock<IUserTenantsHeld>();
        memberships
            .Setup(m => m.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid user, CancellationToken _) => Held(user));
        _memberships = memberships.Object;
    }

    /// <summary>Gets the values the host declares, by setting name.</summary>
    public Dictionary<string, object> Declared { get; } = ExecutionReachSettings.All().ToDictionary(s => s.Name, _ => (object)false, StringComparer.Ordinal)
        .Concat([KeyValuePair.Create(SettingDefinitions.ManualTriggerRecordsTenantOf, (object)"Caller")])
        .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    /// <summary>Gets the server setting rows, by setting name.</summary>
    public Dictionary<string, ServerSettingImplementationConfiguration> Rows { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the people who hold a current membership in the global tenant.</summary>
    public HashSet<Guid> GlobalMembers { get; } = [];

    /// <summary>Gets or sets the failure every setting read answers; null when the reads succeed.</summary>
    public IGenericMessage? SettingFailure { get; set; }

    /// <summary>Gets or sets the failure every membership read answers; null when the reads succeed.</summary>
    public IGenericMessage? MembershipFailure { get; set; }

    /// <summary>Gets or sets a value indicating whether the host reads memberships at all.</summary>
    public bool ReadsMemberships { get; set; } = true;

    /// <summary>Gets how many times a server setting was read.</summary>
    public int SettingReads { get; private set; }

    /// <summary>States a server setting row.</summary>
    /// <param name="setting">The setting's name.</param>
    /// <param name="value">The value the row states.</param>
    /// <param name="active">Whether the row is active.</param>
    public void State(string setting, string value, bool active = true)
        => Rows[setting] = new ServerSettingImplementationConfiguration { Name = setting, SettingValue = value, DataType = "Boolean", IsActive = active };

    /// <summary>Builds the service that makes tenant scopes, over this store.</summary>
    /// <param name="accessor">Holds the caller, which the service elevates around its own reads.</param>
    /// <param name="logger">The logger, or null for none.</param>
    /// <returns>The service.</returns>
    public ExecutionTenantScopes Scopes(IAuthenticationContextAccessor accessor, ILogger<ExecutionTenantScopes>? logger = null)
        => new(_settings, accessor, Declared, ReadsMemberships ? _memberships : null, logger);

    /// <summary>Builds the service that chooses the tenant a person's manual trigger records, over this store.</summary>
    /// <param name="accessor">Holds the caller, which the service elevates around its own reads.</param>
    /// <param name="logger">The logger, or null for none.</param>
    /// <returns>The service.</returns>
    public ManualTriggerTenants ManualTrigger(IAuthenticationContextAccessor accessor, ILogger<ManualTriggerTenants>? logger = null)
        => new(Scopes(accessor), logger);

    private IGenericResult<IServerSettingImplementationConfiguration> Row(string name)
    {
        SettingReads++;
        if (SettingFailure is { } failure)
            return GenericResult<IServerSettingImplementationConfiguration>.Failure(failure);

        return GenericResult<IServerSettingImplementationConfiguration>.Success(Rows.TryGetValue(name, out var row) ? row : default!);
    }

    private IGenericResult<IReadOnlyList<HeldTenant>> Held(Guid user)
    {
        if (MembershipFailure is { } failure)
            return GenericResult<IReadOnlyList<HeldTenant>>.Failure(failure);

        return GenericResult<IReadOnlyList<HeldTenant>>.Success(
            GlobalMembers.Contains(user) ? [new HeldTenant(AuthConstants.GlobalTenantId, true, null)] : []);
    }
}

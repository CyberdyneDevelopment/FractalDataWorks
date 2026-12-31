using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// Reads the cross-tenant change setting and decides (FDW-4459).
/// </summary>
/// <remarks>
/// The order is the setting row (the server's), then the value <see cref="CrossTenantChangeOption"/> declares or a host overrides, then a coded failure. A change inside the
/// caller's own tenant never reads a setting.
/// </remarks>
public sealed class CrossTenantChangePolicy : ICrossTenantChangePolicy
{
    private readonly IEffectiveSettingsProvider _settings;
    private readonly ILogger<CrossTenantChangePolicy> _logger;

    /// <summary>Initializes a new instance of the <see cref="CrossTenantChangePolicy"/> class.</summary>
    /// <param name="settings">The settings provider.</param>
    /// <param name="logger">The logger.</param>
    public CrossTenantChangePolicy(IEffectiveSettingsProvider settings, ILogger<CrossTenantChangePolicy>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<CrossTenantChangePolicy>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default)
    {
        if (actorTenantId is not { } actor)
        {
            return Failure.From(CrossTenantChangeLog<CrossTenantChangePolicy>.ActorTenantMissing(_logger, changeName, ownerTenantId));
        }

        if (actor == ownerTenantId)
        {
            CrossTenantChangeLog<CrossTenantChangePolicy>.Allowed(_logger, changeName, ownerTenantId, actor, "same tenant");
            return Result.Succeeded();
        }

        var allowed = await Resolve(changeName, cancellationToken).ConfigureAwait(false);
        if (!allowed.HasSucceeded(out var allowedValue))
        {
            return allowed.PassUp();
        }

        if (!allowedValue)
        {
            return Failure.From(CrossTenantChangeLog<CrossTenantChangePolicy>.Refused(_logger, changeName, ownerTenantId, actor));
        }

        CrossTenantChangeLog<CrossTenantChangePolicy>.Allowed(_logger, changeName, ownerTenantId, actor, "the setting allows it");
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Resolve(string changeName, CancellationToken cancellationToken)
    {
        var read = await _settings.Read<bool>(changeName, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
        {
            return read.PassUp<bool>();
        }

        if (found.TryGetValue(out var stated))
        {
            return Result<bool>.Succeeded(stated);
        }

        return ServiceTypeDefaults.TryResolve(CrossTenantChangeOption.Instance, changeName, out var declared) && declared is bool answer
            ? Result<bool>.Succeeded(answer)
            : Failure.From(CrossTenantChangeLog<CrossTenantChangePolicy>.SettingNotDeclared(_logger, changeName));
    }
}

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Reads the setting <c>DataStoreOwnerNonMemberWrite</c> as it stands for a tenant (FDW-7990).
/// </summary>
/// <remarks>
/// The order is the value in force for the tenant (the tenant's own, or the platform's where the tenant sets none or the platform locked it),
/// then the value <see cref="DataStoreOwnerWriteOption"/> declares or a host overrides. A read that fails is a failure and never the declared
/// value, and a value that is not one of <see cref="DataStoreNonMemberWrites"/> is a failure.
/// </remarks>
internal sealed class DataStoreNonMemberWriteSetting
{
    private readonly IInheritedSettings _settings;
    private readonly ILogger<DataStoreItemOwnership> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreNonMemberWriteSetting"/> class.</summary>
    /// <param name="settings">Reads the setting in force.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreNonMemberWriteSetting(IInheritedSettings settings, ILogger<DataStoreItemOwnership>? logger)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<DataStoreItemOwnership>.Instance;
    }

    /// <summary>What applies to a write of an item a workspace of the tenant owns.</summary>
    /// <param name="tenantId">The owning workspace's tenant.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The value that applies; a failure when the settings cannot be read or state a value that is none of the choices.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IDataStoreNonMemberWrite>> For(Guid tenantId, CancellationToken cancellationToken = default)
    {
        const string name = SettingDefinitions.DataStoreOwnerNonMemberWrite;
        var read = await _settings.InForce(SettingScope.ForTenant(tenantId), [name], cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled) return read.PassUp<IDataStoreNonMemberWrite>();
        if (!read.HasSucceeded(out var readValue))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return read.Caused(DataStoreItemOwnershipLog<DataStoreItemOwnership>.NonMemberWriteSettingUnread(_logger, name, read.FailureReason().Message)).WithoutValue()
                .PassUp<IDataStoreNonMemberWrite>();
        }

        if (readValue is not { } inForce) return read.PassUp<IDataStoreNonMemberWrite>();

        return inForce.Count > 0 ? Chosen(inForce[0].Value) : Declared();
    }

    [ReturnsResultCodes(61048, 91010, 91764)]
    private Result<IDataStoreNonMemberWrite> Declared()
    {
        var declared = DeclaredSetting.Name(DataStoreOwnerWriteOption.Instance, SettingDefinitions.DataStoreOwnerNonMemberWrite, _logger);
        return !declared.HasSucceeded(out var declaredValue) || declaredValue is null ? declared.PassUp<IDataStoreNonMemberWrite>() : Chosen(declaredValue);
    }

    [ReturnsResultCodes(91764)]
    private Result<IDataStoreNonMemberWrite> Chosen(string value)
    {
        var choice = DataStoreNonMemberWrites.ByName(value);
        return ReferenceEquals(choice, DataStoreNonMemberWrites.NotFound)
            ? Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.NonMemberWriteSettingUnknown(
                _logger, SettingDefinitions.DataStoreOwnerNonMemberWrite, value, string.Join(", ", DataStoreNonMemberWrites.All().Select(option => option.Name))))
            : Result<IDataStoreNonMemberWrite>.Succeeded(choice);
    }
}

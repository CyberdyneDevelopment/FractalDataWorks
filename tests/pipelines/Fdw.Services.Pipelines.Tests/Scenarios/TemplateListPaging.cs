using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>States the default and the largest page as the batch, or states nothing when there is none (FDW-8810).</summary>
internal sealed class TemplateListPaging(int? batch) : IEffectiveSettingsProvider
{
    public Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)
        => Task.FromResult(Read<T>(settingName, tenantId, roleName));

    public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
    {
        var stated = batch is not null && (settingName == SettingDefinitions.MaxPaginationSize || settingName == SettingDefinitions.DefaultPaginationSize);
        return stated && (object)batch!.Value is T typed
            ? GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Of(typed))
            : GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Nothing);
    }
}

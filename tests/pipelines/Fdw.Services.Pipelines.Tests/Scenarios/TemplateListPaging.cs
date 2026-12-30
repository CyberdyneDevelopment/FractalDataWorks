using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>States the default and the largest page as the batch, or states nothing when there is none (FDW-8810).</summary>
internal sealed class TemplateListPaging(int? batch) : IEffectiveSettingsProvider
{
    public Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
    {
        var stated = batch is not null && (settingName == SettingDefinitions.MaxPaginationSize || settingName == SettingDefinitions.DefaultPaginationSize);
        return Task.FromResult(stated && (object)batch!.Value is T typed
            ? Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(typed))
            : Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Nothing));
    }
}

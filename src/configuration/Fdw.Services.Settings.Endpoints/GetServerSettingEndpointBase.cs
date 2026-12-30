using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for getting a server-level setting by name.
/// </summary>
public abstract class GetServerSettingEndpointBase : CrudGetEndpointBase<SettingNameRequest, ServerSettingDetailDto>
{
    private readonly IServerSettingConfigurationProvider _provider;
    private readonly IDescriptionReader _reader;

    /// <summary>Initializes a new instance of the <see cref="GetServerSettingEndpointBase"/> class.</summary>
    /// <param name="logger">Logger for this endpoint.</param>
    /// <param name="provider">Reads the server settings.</param>
    /// <param name="reader">Reads the description of the setting shown, once for the answer (FDW-6208).</param>
    protected GetServerSettingEndpointBase(ILogger<GetServerSettingEndpointBase> logger, IServerSettingConfigurationProvider provider, IDescriptionReader reader) : base(logger)
    {
        _provider = provider;
        _reader = reader;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/server";

    /// <inheritdoc />
    protected override string Route => "/settings/server/{SettingName}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Get server setting by name";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(SettingNameRequest request) => request.SettingName;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ServerSettingDetailDto?>> FindByIdentifier(SettingNameRequest request, CancellationToken ct)
    {
        SettingsEndpointLog<CrudGetEndpointBase<SettingNameRequest, ServerSettingDetailDto>>.GettingServerSetting(Logger, request.SettingName);

        var settingResult = await _provider.Get(request.SettingName, ct).ConfigureAwait(false);
        if (!settingResult.HasSucceeded(out var settingResultValue))
            return settingResult.PassUp<ServerSettingDetailDto?>();
        IServerSettingImplementationConfiguration? setting = settingResultValue;

        if (setting is null)
        {
            SettingsEndpointLog<CrudGetEndpointBase<SettingNameRequest, ServerSettingDetailDto>>.ServerSettingNotFound(Logger, request.SettingName);
            return Result<ServerSettingDetailDto?>.NoValue();
        }

        var detail = new ServerSettingDetailDto
        {
            Id = setting.Id,
            SettingName = setting.Name,
            SettingValue = setting.SettingValue,
            DataType = setting.DataType,
            MinValue = setting.MinValue,
            MaxValue = setting.MaxValue,
            IsActive = setting.IsActive
        };

        // The provider never fills a description on load; one read answers this setting. A read that fails leaves the description empty and the answer carries the
        // notice that says so, read the one way the update route reads it (FDW-10803): someone who repairs the language reads this setting first, so the read route
        // cannot refuse the setting when the language is not set.
        var described = await ServerSettingDescription.FillOrNotice(_reader, Logger, detail, setting.Name, ct).ConfigureAwait(false);
        if (!described.HasSucceeded(out var notice))
            return described.PassUp<ServerSettingDetailDto?>();
        detail.Notice = notice;

        return Result<ServerSettingDetailDto?>.Succeeded(detail);
    }
}

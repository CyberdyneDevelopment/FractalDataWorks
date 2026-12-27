using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for updating an existing server-level setting.
/// </summary>
public abstract class UpdateServerSettingEndpointBase : CrudUpdateEndpointBase<UpdateServerSettingRequest, ServerSettingDetailDto>
{
    private readonly IServerSettingConfigurationProvider _provider;
    private readonly IDescriptionReader _reader;

    /// <summary>Initializes a new instance of the <see cref="UpdateServerSettingEndpointBase"/> class.</summary>
    /// <param name="logger">Logger for this endpoint.</param>
    /// <param name="provider">Reads and saves the server settings.</param>
    /// <param name="reader">Reads the description of the setting after the update, once for the answer (FDW-6208).</param>
    protected UpdateServerSettingEndpointBase(ILogger<UpdateServerSettingEndpointBase> logger, IServerSettingConfigurationProvider provider, IDescriptionReader reader) : base(logger)
    {
        _provider = provider;
        _reader = reader;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/server";

    /// <inheritdoc />
    protected override string Route => "/settings/server/{SettingName}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Update a server setting";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateServerSettingRequest request) => request.SettingName;

    /// <inheritdoc />
    /// <remarks>Without the description: its language is itself a server setting, so a read of it here would refuse the update that repairs the language (FDW-10803).</remarks>
    protected override async Task<IGenericResult<ServerSettingDetailDto?>> FindForUpdate(UpdateServerSettingRequest request, CancellationToken ct)
    {
        var settingResult = await _provider.Get(request.SettingName, ct).ConfigureAwait(false);
        if (!settingResult.IsSuccess)
            return settingResult.ToNewResult<ServerSettingDetailDto?>();
        IServerSettingImplementationConfiguration? setting = settingResult.Value;

        if (setting is null)
        {
            if (SettingDefinitions.TryGet(request.SettingName, out var definition))
            {
                return GenericResult<ServerSettingDetailDto?>.Success(new ServerSettingDetailDto
                {
                    Id = Guid.Empty,
                    SettingName = request.SettingName,
                    SettingValue = string.Empty,
                    DataType = definition.DataType,
                    Description = definition.Description,
                    IsActive = true
                });
            }

            SettingsEndpointLog.ServerSettingNotFound(Logger, request.SettingName);
            return GenericResult<ServerSettingDetailDto?>.Success(null);
        }

        return GenericResult<ServerSettingDetailDto?>.Success(DetailOf(setting));
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<ServerSettingDetailDto>> Update(
        UpdateServerSettingRequest request,
        ServerSettingDetailDto existing,
        CancellationToken ct)
    {
        var settingResult = await _provider.Get(request.SettingName, ct).ConfigureAwait(false);
        if (!settingResult.IsSuccess)
            return settingResult.ToNewResult<ServerSettingDetailDto>();
        IServerSettingImplementationConfiguration? setting = settingResult.Value;

        if (setting is null)
        {
            if (!SettingDefinitions.TryGet(request.SettingName, out var definition))
            {
                SettingsEndpointLog.ServerSettingNotFound(Logger, request.SettingName);
                return GenericResult<ServerSettingDetailDto>.Failure(
                    SettingsEndpointLog.ServerSettingNotFound(Logger, request.SettingName));
            }

            setting = new ServerSettingImplementationConfiguration
            {
                Name = request.SettingName,
                DataType = definition.DataType,
                IsActive = true
            };
        }

        Apply(request, setting);

        var saveResult = await _provider.Save(setting, "ServerSetting", "ServerSetting", setting.Name, ct).ConfigureAwait(false);
        if (saveResult.IsFailure)
        {
            return saveResult.ToNewResult<ServerSettingDetailDto>();
        }

        SettingsEndpointLog.UpdatedServerSetting(Logger, request.SettingName);

        var detail = DetailOf(setting);
        var notices = new List<string>();
        if (await DescribeAnswer(detail, request, existing, ct).ConfigureAwait(false) is { } notRead)
            notices.Add(notRead);

        // A value stored on a record that is switched off is not in force, and the answer says so; the caller states isActive to change that (FDW-8356).
        if (request.SettingValue is not null && !setting.IsActive)
            notices.Add(((IClientMessage)SettingsEndpointLog.ValueNotInForce(Logger, request.SettingName)).ClientText);

        if (notices.Count > 0)
            detail.Notice = string.Join(" ", notices);

        return GenericResult<ServerSettingDetailDto>.Success(detail);
    }

    // The members the request sends, on the setting that is stored.
    private static void Apply(UpdateServerSettingRequest request, IServerSettingImplementationConfiguration setting)
    {
        if (request.SettingValue is not null) setting.SettingValue = request.SettingValue;
        if (request.Description is not null) setting.Description = request.Description;
        if (request.MinValue is not null) setting.MinValue = request.MinValue;
        if (request.MaxValue is not null) setting.MaxValue = request.MaxValue;
        if (request.IsActive.HasValue) setting.IsActive = request.IsActive.Value;
    }

    // The description of the answer. Returns the notice for a description that could not be read, or null.
    private async Task<string?> DescribeAnswer(
        ServerSettingDetailDto detail, UpdateServerSettingRequest request, ServerSettingDetailDto existing, CancellationToken ct)
    {
        if (request.Description is not null)
        {
            // A text the caller stated is what is stored now; a blank removed it.
            detail.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description;
            return null;
        }

        if (existing.Id == Guid.Empty)
        {
            // A setting that had no record has no stored text: its definition's own is shown.
            detail.Description = existing.Description;
            return null;
        }

        // The write stands whatever this read answers, so a failed read is a notice and no text stands in, read the one way the get route reads it (FDW-10803).
        return await ServerSettingDescription.FillOrNotice(_reader, Logger, detail, request.SettingName, ct).ConfigureAwait(false);
    }

    private static ServerSettingDetailDto DetailOf(IServerSettingImplementationConfiguration setting) => new()
    {
        Id = setting.Id,
        SettingName = setting.Name,
        SettingValue = setting.SettingValue,
        DataType = setting.DataType,
        MinValue = setting.MinValue,
        MaxValue = setting.MaxValue,
        IsActive = setting.IsActive
    };
}

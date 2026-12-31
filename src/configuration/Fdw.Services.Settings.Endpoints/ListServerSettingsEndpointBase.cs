using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for listing all server-level settings.
/// </summary>
public abstract class ListServerSettingsEndpointBase : CrudListEndpointBase<ServerSettingSummaryDto>
{
    private readonly IServerSettingConfigurationProvider _provider;
    private readonly IDescriptionReader _reader;

    /// <summary>Initializes a new instance of the <see cref="ListServerSettingsEndpointBase"/> class.</summary>
    /// <param name="logger">Logger for this endpoint.</param>
    /// <param name="provider">Reads the server settings.</param>
    /// <param name="reader">Reads the descriptions of the settings listed, once for the answer (FDW-6208).</param>
    protected ListServerSettingsEndpointBase(ILogger<ListServerSettingsEndpointBase> logger, IServerSettingConfigurationProvider provider, IDescriptionReader reader) : base(logger)
    {
        _provider = provider;
        _reader = reader;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/server";

    /// <inheritdoc />
    protected override string EndpointSummary => "List server settings";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the server-level setting definitions, paged. ?q= finds text in the name and the description, as far as the DescriptionSearchReach setting " +
        "reaches, in the one query that reads the settings; ?match= says how the text is compared; ?id= keeps those ids.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<ServerSettingSummaryDto>>> LoadItems(CancellationToken ct)
    {
        SettingsEndpointLog<CrudListEndpointBase<ServerSettingSummaryDto>>.ListingServerSettings(Logger);

        // The settings the search selects, searched in the one query that reads them (FDW-8147). The provider reads no text with its rows: the descriptions
        // service reads the description language through these settings, so the texts are read once below for the settings listed.
        var allResult = await _provider.ReadEvery(
            Search.Ids, Search.Search, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
        if (!allResult.HasSucceeded(out var all) || all is not { } selected)
        {
            return allResult.PassUp<List<ServerSettingSummaryDto>>();
        }

        var items = selected
            .Select(s => new ServerSettingSummaryDto
            {
                Id = s.Id,
                SettingName = s.Name,
                SettingValue = s.SettingValue,
                DataType = s.DataType,
                IsActive = s.IsActive
            })
            .ToList();

        // The provider never fills a description on load; one read of the descriptions answers the whole list. A read that fails leaves the descriptions empty: with no search
        // the list still answers, carrying the notice that says the descriptions could not be read, so the console shows the settings when the server states no description
        // language (FDW-10803); a search over descriptions keeps failing at the read above, because that search cannot be done without the language.
        var filled = await _reader.Fill(ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, items, item => item.Id, (item, text) => item.Description = text, ct).ConfigureAwait(false);
        // A cancelled request passes up as cancelled, not as a list with a notice: nothing stands in for a cancellation.
        if (filled.IsCancelled)
        {
            return filled.PassUp<List<ServerSettingSummaryDto>>();
        }

        if (filled.IsFailure)
        {
            // A search keeps failing: the read above was given the same Search.Search, so a search asked (Search.Search is not null, which a blank or absent q is not)
            // already did what it could; it cannot be answered with a notice. No search reaches the notice below.
            if (Search.Search is not null)
            {
                return filled.PassUp<List<ServerSettingSummaryDto>>();
            }

            var cause = filled.FailureReason();
            return Result<List<ServerSettingSummaryDto>>.Succeeded(
                items,
                new ListNoticeMessage(((IClientMessage)SettingsEndpointLog<CrudListEndpointBase<ServerSettingSummaryDto>>.DescriptionsNotReadForList(Logger, cause.Message)).ClientText, cause.Code));
        }

        return Result<List<ServerSettingSummaryDto>>.Succeeded(items);
    }
}

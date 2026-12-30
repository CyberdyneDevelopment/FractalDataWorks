using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Services.Pipelines.Scripts;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Lists the stored SQL scripts, a page at a time (FDW-1442).</summary>
/// <remarks>
/// A page is one query on the scripts' domain table, which searches and reads each script's description with its row, then one read of the records of the
/// page's scripts together (FDW-8145); no script is read by itself. A script on the page that has no record fails the page.
/// </remarks>
public abstract class ListScriptsEndpointBase : CrudPageEndpointBase<ISqlScriptImplementationConfiguration, ScriptSummaryPayload>
{
    private readonly ScriptConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListScriptsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored scripts.</param>
    protected ListScriptsEndpointBase(ILogger<ListScriptsEndpointBase> logger, ScriptConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "scripts";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of stored scripts in name order. ?q= finds text in the name and the description, as far as the DescriptionSearchReach setting " +
        "reaches; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether " +
        "another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<ISqlScriptImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct) =>
        _provider.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.RecordOnly,
            ConfigurationReadOptions.Whole,
            ct);

    /// <inheritdoc />
    protected override ValueTask<bool> Include(ISqlScriptImplementationConfiguration item, CancellationToken ct) =>
        ValueTask.FromResult(!string.IsNullOrWhiteSpace(item.Name));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ScriptSummaryPayload>> ToSummary(ISqlScriptImplementationConfiguration item, CancellationToken ct) =>
        Task.FromResult<Result<ScriptSummaryPayload>>(item is SqlScriptConfiguration script
            ? Result<ScriptSummaryPayload>.Succeeded(new ScriptSummaryPayload
            {
                Name = script.Name, Description = script.Description, Connection = script.DataStoreName, Kind = script.Kind,
            })
            : Failure.From(ScriptEndpointLog<CrudPageEndpointBase<ISqlScriptImplementationConfiguration, ScriptSummaryPayload>>.NotASqlScript(Logger, item.Name, item.Implementation)));
}

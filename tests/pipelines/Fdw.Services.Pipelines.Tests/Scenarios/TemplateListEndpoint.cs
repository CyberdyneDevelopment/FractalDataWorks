using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>The templates list with its two reads answered by the scenario's store (FDW-8810), and no Tags service (FDW-8857).</summary>
internal sealed class TemplateListEndpoint : ListPipelineTemplatesEndpointBase
{
    public TemplateListEndpoint(ILogger<ListPipelineTemplatesEndpointBase> logger)
        : base(logger, null!)
    {
    }

    public TemplateListStore Store { get; set; } = null!;

    public Task<IGenericResult<ConfigurationPage<DomainConfiguration>>> Load(PaginatedListRequest paging, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        TaggedWith = tags;
        return LoadPage(paging, cancellationToken);
    }

    protected override Task<IGenericResult<ConfigurationPage<DomainConfiguration>>> ReadPipelines(PaginatedListRequest batch, CancellationToken ct)
    {
        if (Store.BaseReadsThePipelines)
        {
            return base.ReadPipelines(batch, ct);
        }

        Store.Batches.Add((batch.Skip, batch.Take));
        if (Store.FailBatchAt == batch.Skip)
        {
            return Task.FromResult<IGenericResult<ConfigurationPage<DomainConfiguration>>>(
                GenericResult<ConfigurationPage<DomainConfiguration>>.Failure(new GenericMessage($"the store did not answer for the batch at {batch.Skip}")));
        }

        var rows = Store.Rows.Skip(batch.Skip).Take(batch.Take).ToList();
        var hasMore = Store.Rows.Count > batch.Skip + batch.Take;
        return Task.FromResult<IGenericResult<ConfigurationPage<DomainConfiguration>>>(
            GenericResult<ConfigurationPage<DomainConfiguration>>.Success(
                new ConfigurationPage<DomainConfiguration>(batch.Skip, batch.Take, hasMore, _ => rows.ToAsyncEnumerable())));
    }

    protected override Task<IGenericResult<IPipelineImplementationConfiguration>> ReadRecord(string name, CancellationToken ct)
    {
        Store.Records.Add(name);
        if (name == Store.Unreadable)
        {
            return Task.FromResult<IGenericResult<IPipelineImplementationConfiguration>>(
                GenericResult<IPipelineImplementationConfiguration>.Failure(new GenericMessage($"the store did not answer for {name}")));
        }

        var record = new Mock<IPipelineImplementationConfiguration>();
        record.As<ITemplatePipelineConfiguration>().SetupGet(r => r.IsTemplate).Returns(Store.Templates.Contains(name));
        return Task.FromResult<IGenericResult<IPipelineImplementationConfiguration>>(GenericResult<IPipelineImplementationConfiguration>.Success(record.Object));
    }
}

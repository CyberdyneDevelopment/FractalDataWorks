using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests.Endpoints;

/// <summary>
/// FDW-8810: the pipeline templates list reads the pipelines in batches the paging settings give, asks each for its own record, and cuts its page from the
/// templates; a record that cannot be read fails the list, and a missing paging setting fails it too.
/// </summary>
/// <remarks>
/// Not covered here: tags and search. They narrow the pipelines in the base list's read (<c>ListPipelinesEndpointBase.LoadPage</c>), which the sweep calls unchanged
/// for every batch and which these tests replace; a proof of them needs the real provider, so it is a host proof.
/// </remarks>
public sealed class ListPipelineTemplatesEndpointTests
{
    private const int Batch = 3;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ATemplatePastTheFirstBatchOfPipelinesIsListed()
    {
        var list = Endpoint(Pipelines(7, template: [7]));

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        (await Names(page)).ShouldBe(["p7"]);
        page.Value!.Total.ShouldBe(1);
        page.Value.HasMore.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task EveryPipelineIsReadOnceInBatchesOfTheSettingAndNoLargerBatchIsAsked()
    {
        var store = Pipelines(7, template: [7]);
        var list = Endpoint(store);

        await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        store.Batches.ShouldBe([(0, Batch), (3, Batch), (6, Batch)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AFullPageOfTemplatesSaysThereIsMoreAndTheLastPageDoesNot()
    {
        var list = Endpoint(Pipelines(9, template: [1, 3, 5, 7, 9]));

        var first = await list.Load(new PaginatedListRequest { Skip = 0, Take = 2 });
        var middle = await list.Load(new PaginatedListRequest { Skip = 2, Take = 2 });
        var last = await list.Load(new PaginatedListRequest { Skip = 4, Take = 2 });

        (await Names(first)).ShouldBe(["p1", "p3"]);
        first.Value!.HasMore.ShouldBeTrue();
        (await Names(middle)).ShouldBe(["p5", "p7"]);
        middle.Value!.HasMore.ShouldBeTrue();
        (await Names(last)).ShouldBe(["p9"]);
        last.Value!.HasMore.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ThePageTotalIsTheNumberOfTemplatesNotOfPipelines()
    {
        var list = Endpoint(Pipelines(9, template: [2, 4, 8]));

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 1 });

        page.Value!.Total.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineWhoseOwnRecordCannotBeReadFailsTheListAndIsNotLeftOut()
    {
        var store = Pipelines(7, template: [2, 7]);
        store.Unreadable = "p5";
        var list = Endpoint(store);

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        page.IsFailure.ShouldBeTrue("a shorter list would hide a template");
        page.CurrentMessage.ShouldBe("the store did not answer for p5");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailedReadOfAPageOfPipelinesIsReturnedAsItIs()
    {
        var store = Pipelines(7, template: [7]);
        store.FailBatchAt = 3;
        var list = Endpoint(store);

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        page.IsFailure.ShouldBeTrue();
        page.CurrentMessage.ShouldBe("the store did not answer for the batch at 3");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AMissingPagingSettingFailsTheListAndNothingIsRead()
    {
        var store = Pipelines(7, template: [7]);
        var list = Endpoint(store, batch: null);

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        page.IsFailure.ShouldBeTrue();
        store.Batches.ShouldBeEmpty();
        store.Records.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task APipelineWithNoNameIsNeverAskedForItsRecordAndIsNotATemplate()
    {
        var store = Pipelines(4, template: [1, 2, 3, 4]);
        store.Rows[1] = new DomainConfiguration { Id = Guid.NewGuid(), Name = "  " };
        var list = Endpoint(store);

        var page = await list.Load(new PaginatedListRequest { Skip = 0, Take = 10 });

        (await Names(page)).ShouldBe(["p1", "p3", "p4"]);
        store.Records.ShouldNotContain("  ");
    }

    private static Store Pipelines(int count, int[] template)
        => new([.. Enumerable.Range(1, count).Select(n => new DomainConfiguration { Id = Guid.NewGuid(), Name = $"p{n}" })], [.. template.Select(n => $"p{n}")]);

    private static TemplateList Endpoint(Store store, int? batch = Batch)
    {
        var list = Factory.Create<TemplateList>(
            context => context.AddTestServices(services => services.AddSingleton<IEffectiveSettingsProvider>(new Paging(batch))),
            NullLogger<ListPipelineTemplatesEndpointBase>.Instance);
        list.Store = store;
        return list;
    }

    private static async Task<List<string>> Names(IGenericResult<ConfigurationPage<DomainConfiguration>> page)
    {
        var names = new List<string>();
        await foreach (var item in page.Value!.Items)
        {
            names.Add(item.Name);
        }

        return names;
    }

    /// <summary>The pipelines the base list would read, the names that are templates, and what the sweep asked.</summary>
    private sealed class Store(List<DomainConfiguration> rows, HashSet<string> templates)
    {
        public List<DomainConfiguration> Rows { get; } = rows;

        public HashSet<string> Templates { get; } = templates;

        public List<(int Skip, int Take)> Batches { get; } = [];

        public List<string> Records { get; } = [];

        public string? Unreadable { get; set; }

        public int? FailBatchAt { get; set; }
    }

    private sealed class TemplateList : ListPipelineTemplatesEndpointBase
    {
        public TemplateList(ILogger<ListPipelineTemplatesEndpointBase> logger)
            : base(logger, null!)
        {
        }

        public Store Store { get; set; } = null!;

        public Task<IGenericResult<ConfigurationPage<DomainConfiguration>>> Load(PaginatedListRequest paging) => LoadPage(paging, CancellationToken.None);

        protected override Task<IGenericResult<ConfigurationPage<DomainConfiguration>>> ReadPipelines(PaginatedListRequest batch, CancellationToken ct)
        {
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

    /// <summary>States the default and the largest page as the batch, or states nothing when there is none.</summary>
    private sealed class Paging(int? batch) : IEffectiveSettingsProvider
    {
        public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
        {
            var stated = batch is not null && (settingName == SettingDefinitions.MaxPaginationSize || settingName == SettingDefinitions.DefaultPaginationSize);
            return stated && (object)batch!.Value is T typed
                ? GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Of(typed))
                : GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Nothing);
        }
    }
}

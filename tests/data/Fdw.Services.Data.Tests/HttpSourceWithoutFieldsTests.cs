using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Fdw.Services.Connections.Http.Paging;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Tests.StableReads;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A data set over an HTTP container that declares no fields (FDW-10437): its read fails with the reason, and the remote gets no request.
/// </summary>
public sealed class HttpSourceWithoutFieldsTests : IDisposable
{
    private readonly CountingRemote _remote = new();
    private readonly HttpClient _client;

    public HttpSourceWithoutFieldsTests() => _client = new HttpClient(_remote) { BaseAddress = new Uri("http://remote.test/api/") };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASimpleDataSetIsRefused()
    {
        await using var teams = Teams();
        var (context, _) = SimpleDataSetStreamTests.Context(Mock.Of<IDataConnection>(), teams);

        var opened = await new SimpleDataSetType().OpenStream(context, new QueryCommand<Dictionary<string, object?>>(), batchSize: 3, TestContext.Current.CancellationToken);

        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        List<IGenericResult<DataRecord>> read = [];
        await foreach (var record in opened.Value.ShouldNotBeNull().Read(TestContext.Current.CancellationToken))
            read.Add(record);

        Refused(read.ShouldHaveSingleItem());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFederatedDataSetIsRefused()
    {
        await using var teams = Teams();
        var context = FederatedDataSetTypeTests.Context(
            [FederatedDataSetTypeTests.Source("Orders", "Order", ("Key", "k")), FederatedDataSetTypeTests.Source("Customers", "Customer", ("Key", "k"))],
            new DataSetJoinConfiguration
            {
                LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1,
                Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "Key", RightFieldName = "Key" }],
            },
            teams,
            new FederatedDataSetTypeTests.Records(FederatedDataSetTypeTests.Schema("k"), [["a"]]));

        Refused(await FederatedDataSetTypeTests.Run(context));
    }

    public void Dispose()
    {
        _client.Dispose();
        _remote.Dispose();
    }

    private void Refused(IGenericResult read)
    {
        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("declare its fields");
        _remote.Requests.ShouldBe(0);
    }

    // The stream an HTTP connection opens over a container that declares no fields.
    private HttpPagedRecordSource Teams()
    {
        var plan = HttpPaging.PlanFor(
            "SingleResponse", new HttpPagingSettings("Remote", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase), NullLogger.Instance), HttpReadWindow.All);
        plan.IsSuccess.ShouldBeTrue(plan.CurrentMessage);
        return new HttpPagedRecordSource(
            _client, new HttpRequestMessage(HttpMethod.Get, new Uri("teams", UriKind.Relative)), Mock.Of<IHttpProtocol>(), Mock.Of<IStorageContainer>(), [], plan.Value!, NullLogger.Instance);
    }

    private sealed class CountingRemote : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}

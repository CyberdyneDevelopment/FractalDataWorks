using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Graphs.Tests;

/// <summary>FDW-5291: a read that cannot start answers its own named failure, before any graph is built or run.</summary>
public sealed class GraphDataSetRunnerTests
{
    private static GraphDataSetRunner Runner(int rows = 10, int seconds = 5, int capacity = 2) =>
        new(new GraphDataSetReadOptions(rows, seconds, capacity), NoContributions.Scopes(), NullLogger<GraphDataSetRunner>.Instance);

    private static GraphDataSetConfiguration Graph(string? component, string? output)
    {
        var graph = new GraphDataSetConfiguration { Name = "Weather", Implementation = "Graph", FieldsOutComponent = component, FieldsOutOutput = output };
        graph.Components.Add(new GraphDataSetComponentConfiguration { Name = "src", ComponentType = "DataSetSource" });
        return graph;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task AGraphWithNoStatedEndForItsFieldsOutIsNotBound()
    {
        var result = await Runner().Read(new Mock<IDataGateway>().Object, Graph(null, null), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetNotBoundCode>();
    }

    [Theory]
    [InlineData(0, 5, 2)]
    [InlineData(10, 0, 2)]
    [InlineData(10, 5, 0)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task ALimitThatIsNotAPositiveNumberRefusesTheReadByName(int rows, int seconds, int capacity)
    {
        var result = await Runner(rows, seconds, capacity).Read(new Mock<IDataGateway>().Object, Graph("src", "output"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetLimitNotStatedCode>();
    }

    private static GraphDataSetConfiguration OneSource()
    {
        var graph = Graph("src", "output");
        graph.Components[0].DataSetName = "Readings";
        graph.Components[0].BatchSize = 2;
        return graph;
    }

    private static IDataGateway Serving(Func<IRecordSource<DataRecord>> source)
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(Result<IRecordSource<DataRecord>>.Succeeded(source())));
        return gateway.Object;
    }

    private static IDataGateway ServingRows(int count)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows =
            [.. Enumerable.Range(0, count).Select(i => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["Id"] = i })];
        return Serving(() => new RowListRecordSource(RowListRecordSource.SchemaOfRows(rows), rows));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task AGraphOfOneDataSetSourceIsRunThroughTheGatewayAndEveryRowIsAnswered()
    {
        var result = await Runner(rows: 100).Read(ServingRows(5), OneSource(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(row => (int)row["Id"]!).OrderBy(id => id).ShouldBe([0, 1, 2, 3, 4]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task AReadOverTheRowLimitAnswersTheNamedFailureAndNoRows()
    {
        var result = await Runner(rows: 3).Read(ServingRows(5), OneSource(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetRowLimitExceededCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task AReadOfExactlyTheRowLimitIsAnsweredWhole()
    {
        var result = await Runner(rows: 4).Read(ServingRows(4), OneSource(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(4);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task AReadThatRunsPastTheTimeLimitAnswersTheNamedFailureAndNoRows()
    {
        var result = await Runner(seconds: 1).Read(Serving(() => new BlockingRecordSource()), OneSource(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetTimeLimitExceededCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task ASourceThatCannotBeOpenedAnswersTheRunFailureNamingTheReason()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("source unavailable")));

        var result = await Runner().Read(gateway.Object, OneSource(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FailureReason().Code.ShouldBe("DATA-21073");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task ASourceThatRefusesTheCallerAnswersTheRefusalAndNamesTheDataSet()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "The caller may not read 'Readings'.", "DATA-101999", "Data")));

        var result = await Runner().Read(gateway.Object, OneSource(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsForbidden(result).ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("DATA-101999");
        result.FailureReason().Code.ShouldBe("DATA-21073");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Weather");
        result.Details.ShouldNotBeNull().GetValue<string>("dataSet").ShouldBe("Weather");
    }

    // Why RunFailed is called directly: its three guards (`!x.HasSucceeded(out var v) || v is null`) also hand it a success with no value (a
    // None's WithoutValue in 2.0), and no public path makes one today; the helper's answer to it is pinned here (FDW-7926).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARunStepThatSucceededWithNoValueAnswersTheRunFailure()
    {
        var runFailed = typeof(GraphDataSetRunner).GetMethod("RunFailed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).ShouldNotBeNull();

        var result = runFailed.Invoke(Runner(), ["Weather", Result<object>.NoValue().WithoutValue()]).ShouldBeOfType<Result<IReadOnlyList<IDictionary<string, object?>>>>();

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetRunFailedCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5291")]
    public async Task ACallerWhoCancelsIsNotAnsweredAsTheTimeLimit()
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancelled.CancelAfter(TimeSpan.FromMilliseconds(200));

        var result = await Runner(seconds: 30).Read(Serving(() => new BlockingRecordSource()), OneSource(), cancelled.Token);

        // FDW-6067: the caller's cancel passes up whole, never as a failed run.
        result.IsCancelled.ShouldBeTrue();
        result.Code.ShouldNotBeOfType<GraphDataSetTimeLimitExceededCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW9027")]
    public async Task ACancelThatLandsBeforeTheFirstStepIsAnsweredAsTheCancelAndNotThrown()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var result = await Runner(seconds: 30).Read(Serving(() => new BlockingRecordSource()), OneSource(), cancelled.Token);

        // FDW-6067 on 2.0: the caller's cancel passes up whole, never as a failed run (internal's FDW-9027 answers it as GraphDataSetRunFailed).
        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
        result.Code.ShouldNotBeOfType<GraphDataSetRunFailedCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW9027")]
    public async Task ACancelThatLandsInsideAStepIsAnsweredAsTheSameCancel()
    {
        using var cancelled = new CancellationTokenSource();

        var result = await Runner(seconds: 30).Read(Serving(() => new CancellingRecordSource(cancelled)), OneSource(), cancelled.Token);

        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
        result.Code.ShouldNotBeOfType<GraphDataSetRunFailedCode>();
    }
}

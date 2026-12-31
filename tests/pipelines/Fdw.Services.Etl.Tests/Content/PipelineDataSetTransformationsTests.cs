using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Content;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Content;

/// <summary>FDW-11040: the transformations a data set applies, and those of the data sets under it, belong to the pipeline that reads it.</summary>
public sealed class PipelineDataSetTransformationsTests
{
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new(MockBehavior.Strict);

    [Fact]
    public async Task TheStagesOfADataSetAndOfTheDataSetsUnderItAreBothRead()
    {
        var outer = Guid.CreateVersion7();
        var inner = Guid.CreateVersion7();
        Stored(Graph("outer", outer, "inner"));
        Stored(Graph("inner", inner, null));

        var read = await PipelineDataSetTransformations.Read(
            _dataSets.Object, ["outer", "{{chosen}}"], NullLogger<PipelineClosures>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var ids).ShouldBeTrue();
        ids.ShouldBe([outer, inner]);
    }

    [Fact]
    public async Task ADataSetThatCannotBeReadFailsTheRead()
    {
        _dataSets.Setup(provider => provider.Get("outer", ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("data set store unavailable")));

        var read = await PipelineDataSetTransformations.Read(
            _dataSets.Object, ["outer"], NullLogger<PipelineClosures>.Instance, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeFalse();
    }

    private static GraphDataSetConfiguration Graph(string name, Guid transformation, string? under)
    {
        var graph = new GraphDataSetConfiguration { Id = Guid.CreateVersion7(), Name = name, Implementation = "Graph" };
        var component = new GraphDataSetComponentConfiguration { DataSetName = under ?? string.Empty };
        component.Stages.Add(new GraphDataSetStageConfiguration { ComputeTransformationId = transformation });
        graph.Components.Add(component);
        graph.FieldsOutComponent = name;
        graph.FieldsOutOutput = name;
        return graph;
    }

    private void Stored(GraphDataSetConfiguration dataSet) =>
        _dataSets.Setup(provider => provider.Get(dataSet.Name, ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(dataSet));
}

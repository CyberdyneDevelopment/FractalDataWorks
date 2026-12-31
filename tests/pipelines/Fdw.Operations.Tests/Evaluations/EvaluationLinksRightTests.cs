using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>FDW-11040: an evaluation is attached to a pipeline, or taken off it, only by a caller who may change the pipeline.</summary>
[Trait("Category", "Security")]
public sealed class EvaluationLinksRightTests
{
    private const string Store = "PlatformConfiguration";

    private static readonly Guid Subject = Guid.Parse("00000000-0000-0000-0000-000000011042");

    public EvaluationLinksRightTests()
    {
        // The evaluation type registers itself when its assembly is first used.
        RuntimeHelpers.RunModuleConstructor(typeof(PipelineRunEvaluationType).Module.ModuleHandle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    public async Task AnAttachAndADetachAtAPipelineAreRefusedWithoutTheRight(bool attach)
    {
        var writes = new List<IDataCommand>();
        var links = Links(writes);

        var answer = attach
            ? await links.Attach("Pipeline", Subject, "Slow", TestContext.Current.CancellationToken)
            : await links.Detach("Pipeline", Subject, "Slow", TestContext.Current.CancellationToken);

        answer.CurrentMessage.ShouldNotBeNull().ShouldContain("not a manager");
        writes.ShouldBeEmpty();
    }

    private static EvaluationLinks Links(List<IDataCommand> writes)
    {
        var stored = new PipelineRunEvaluationConfiguration { Id = Guid.CreateVersion7(), Name = "Slow", Domain = "Evaluation", Implementation = "PipelineRun" };
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        evaluations
            .Setup(t => t.Get("Slow", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEvaluationImplementationConfiguration>.Succeeded(stored));
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => writes.Add(command))
            .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(Store)).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var cited = new Mock<ICitedConfigurations>();
        cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Current));
        var right = new Mock<IEvaluationSubjectChangeRight>();
        right.Setup(r => r.Judges(It.IsAny<IEvaluationSubjectKind>())).Returns(true);
        right.Setup(r => r.MayChange(It.IsAny<IEvaluationSubjectKind>(), Subject, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("not a manager of an owning workspace")));
        return new EvaluationLinks(gateways.Object, evaluations.Object, cited.Object, Store, [right.Object], NullLogger<EvaluationLinks>.Instance);
    }
}

using System.Collections.Generic;
using System.Threading;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// FDW-6221: an evaluation is attached only to a subject that exists. The data set's key to its subject is gone from the database (a filtered
/// unique index cannot be referenced), so the link asks the citation check, by the container the subject kind declares, before it writes.
/// </summary>
public sealed class EvaluationLinksCitationTests
{
    private const string Store = "PlatformConfiguration";
    private static readonly Guid Subject = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid EvaluationId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private readonly Mock<ICitedConfigurations> _cited = new();
    private readonly Mock<IConfigurationGateway> _gateway = new();
    private readonly List<IDataCommand> _written = [];

    private EvaluationLinks Links(string subjectKind = "DataSet")
    {
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        var slow = new EvaluationImplementationConfiguration { Id = EvaluationId, Name = "Slow", SubjectKind = subjectKind };
        evaluations
            .Setup(t => t.Get("Slow", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(slow));
        evaluations
            .Setup(t => t.Get(EvaluationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(slow));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(Store)).Returns(GenericResult<IConfigurationGateway>.Success(_gateway.Object));
        _gateway
            .Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success([]));
        _gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Current));
        return new EvaluationLinks(gateways.Object, evaluations.Object, _cited.Object, Store, NullLogger<EvaluationLinks>.Instance);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachWritesTheLinkWhenTheSubjectExists()
    {
        var attached = await Links().Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        attached.IsSuccess.ShouldBeTrue();
        _written.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachRefusesASubjectThatDoesNotExistAndWritesNothing()
    {
        var links = Links();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Subject, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Absent));

        var attached = await links.Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("EvaluationSubjectNotFound");
        _written.ShouldBeEmpty();
    }

    // FDW-8397: conn.ConnectionEvaluation holds no foreign key to conn.Connection, so an evaluation attached to a connection Id nothing holds is refused here, by the citation.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachRefusesAConnectionThatDoesNotExistAndWritesNothing()
    {
        var links = Links("Connection");
        _cited
            .Setup(c => c.StateOf(It.Is<Citation>(citation => citation.Container == "conn.Connection"), Subject, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Absent));

        var attached = await links.Attach("Connection", Subject, "Slow", TestContext.Current.CancellationToken);

        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("EvaluationSubjectNotFound");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachRefusesASubjectThatWasRetiredForItsOwnReasonAndWritesNothing()
    {
        var links = Links();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Subject, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Retired));

        var attached = await links.Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("EvaluationSubjectRetired");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task EvaluationsAlreadyOnARetiredSubjectStillReadAndComeOffWithoutAskingWhetherItExists()
    {
        var links = Links();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Subject, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Retired));
        _gateway
            .Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(
                [new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = Subject, EvaluationId = EvaluationId }]));

        var read = await links.EvaluationsOf("DataSet", Subject, TestContext.Current.CancellationToken);
        var detached = await links.Detach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        detached.IsSuccess.ShouldBeTrue();
        _cited.Verify(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachAsksForTheSubjectTheKindDeclaresItCites()
    {
        await Links().Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        _cited.Verify(c => c.StateOf(It.Is<Citation>(citation => citation.Container == "data.DataSet"), Subject, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AttachFailsWhenTheCitationCannotBeChecked()
    {
        var links = Links();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Failure(new GenericMessage("gateway exploded")));

        var attached = await links.Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        attached.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void EveryKindStatesWhatItCitesAndOnlyTheConnectionAndTheDataSetAreCheckedHere()
    {
        EvaluationSubjectKinds.All().ShouldAllBe(kind => kind.Cites != null);
        EvaluationSubjectKinds.All().Where(kind => kind.Cites.Container is not null).Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal).ToList().ShouldBe(["Connection", "DataSet"]);
        EvaluationSubjectKinds.ByName("Connection").Cites.Container.ShouldBe("conn.Connection");
        EvaluationSubjectKinds.ByName("DataSet").Cites.Container.ShouldBe("data.DataSet");
    }
}

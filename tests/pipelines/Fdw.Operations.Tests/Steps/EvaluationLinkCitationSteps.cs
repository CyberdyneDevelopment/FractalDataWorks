using System.Collections.Generic;
using System.Threading;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.Dates;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality.Evaluations.QualityNotNull;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of EvaluationLinksCitation.feature (FDW-6221, FDW-8397, FDW-9500): the real <see cref="EvaluationLinks"/> over a configuration gateway that records what is
/// written, and a citation check whose answer each scenario states.
/// </summary>
[Binding]
internal sealed class EvaluationLinkCitationSteps
{
    private const string Store = "PlatformConfiguration";
    private static readonly Guid Subject = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid EvaluationId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private readonly Mock<ICitedConfigurations> _cited = new();
    private readonly Mock<IConfigurationGateway> _gateway = new();
    private readonly Mock<IEvaluationConfigurationProvider> _evaluations = new();
    private readonly List<IDataCommand> _written = [];
    private IGenericResult? _attached;
    private IGenericResult? _read;
    private IGenericResult? _detached;

    public EvaluationLinkCitationSteps()
    {
        _gateway
            .Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success([]));
        _gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));
    }

    private EvaluationLinks Links()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(Store)).Returns(GenericResult<IConfigurationGateway>.Success(_gateway.Object));
        return new EvaluationLinks(gateways.Object, _evaluations.Object, _cited.Object, Store, NullLogger<EvaluationLinks>.Instance);
    }

    private void CitedAs(ICitedState state) =>
        _cited.Setup(c => c.StateOf(It.IsAny<Citation>(), Subject, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<ICitedState>.Success(state));

    [Given("a QualityNotNull evaluation {string}")]
    public void AQualityNotNullEvaluation(string name) =>
        Stored(new QualityNotNullEvaluationConfiguration { Id = EvaluationId, Name = name, Domain = "Evaluation", Implementation = "QualityNotNull" });

    // A Date evaluation judges every subject, so it attaches at a connection, the kind no other type in this project's references attaches at (FDW-9500).
    [Given("a Date evaluation {string}")]
    public void ADateEvaluation(string name) =>
        Stored(new DateEvaluationConfiguration
        {
            Id = EvaluationId, Name = name, Domain = "Evaluation", Implementation = "Date", Moment = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), TimeZone = "UTC", Granularity = "Day",
        });

    private void Stored(IEvaluationImplementationConfiguration evaluation)
    {
        _evaluations
            .Setup(t => t.Get(evaluation.Name, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(evaluation));
        _evaluations
            .Setup(t => t.Get(EvaluationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(evaluation));
    }

    [Given("the subject is current")]
    public void TheSubjectIsCurrent() => CitedAs(CitedStates.Current);

    [Given("the subject is absent")]
    public void TheSubjectIsAbsent() => CitedAs(CitedStates.Absent);

    [Given("the subject is retired")]
    public void TheSubjectIsRetired() => CitedAs(CitedStates.Retired);

    [Given("the citation check fails")]
    public void TheCitationCheckFails() =>
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Failure(new GenericMessage("gateway exploded")));

    [Given("the subject holds a link to {string}")]
    public void TheSubjectHoldsALink(string name) =>
        _gateway
            .Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(
                [new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = Subject, EvaluationId = EvaluationId }]));

    [When("{string} is attached at the {word} subject")]
    public async Task IsAttached(string name, string kind) => _attached = await Links().Attach(kind, Subject, name, TestContext.Current.CancellationToken);

    [When("the evaluations of the {word} subject are read")]
    public async Task TheEvaluationsAreRead(string kind) => _read = await Links().EvaluationsOf(kind, Subject, TestContext.Current.CancellationToken);

    [When("{string} is detached from the {word} subject")]
    public async Task IsDetached(string name, string kind) => _detached = await Links().Detach(kind, Subject, name, TestContext.Current.CancellationToken);

    [Then("the attach succeeds")]
    public void TheAttachSucceeds()
    {
        var attached = Assert.IsAssignableFrom<IGenericResult>(_attached);
        Assert.True(attached.IsSuccess, attached.CurrentMessage);
    }

    [Then("the attach fails")]
    public void TheAttachFails() => Assert.True(Assert.IsAssignableFrom<IGenericResult>(_attached).IsFailure);

    [Then("the attach is refused with {string}")]
    public void TheAttachIsRefusedWith(string code)
    {
        var attached = Assert.IsAssignableFrom<IGenericResult>(_attached);
        Assert.True(attached.IsFailure);
        Assert.Equal(code, Assert.IsAssignableFrom<IResultCode>(attached.Code).Name);
    }

    [Then("one link is written")]
    public void OneLinkIsWritten() => Assert.Single(_written);

    [Then("nothing is written")]
    public void NothingIsWritten() => Assert.Empty(_written);

    [Then("the citation asked for is {string}")]
    public void TheCitationAskedForIs(string container) =>
        _cited.Verify(c => c.StateOf(It.Is<Citation>(citation => string.Equals(citation.Container, container, StringComparison.Ordinal)), Subject, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the read and the detach succeed")]
    public void TheReadAndTheDetachSucceed()
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_read).IsSuccess);
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_detached).IsSuccess);
    }

    [Then("the citation is never asked")]
    public void TheCitationIsNeverAsked() => _cited.Verify(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("every subject kind states what it cites")]
    public static void EveryKindStatesWhatItCites() => Assert.All(EvaluationSubjectKinds.All(), kind => Assert.NotNull(kind.Cites));

    [Then("the kinds that cite a container are {string}")]
    public static void TheKindsThatCiteAContainerAre(string kinds) =>
        Assert.Equal(
            kinds.Split(", "),
            EvaluationSubjectKinds.All().Where(kind => kind.Cites.Container is not null).Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal));

    [Then("the kind {string} cites {string}")]
    public static void TheKindCites(string kind, string container) => Assert.Equal(container, EvaluationSubjectKinds.ByName(kind).Cites.Container);
}

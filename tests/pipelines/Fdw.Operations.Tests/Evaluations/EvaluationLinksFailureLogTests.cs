using System.Collections.Generic;
using System.Threading;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality.Evaluations.QualityNotNull;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// FDW-8921: each refusal EvaluationLinks makes (an unknown subject kind, an evaluation whose type does not attach at the kind (FDW-9589), an evaluation that does not exist, a subject that
/// does not exist or was retired, a link that exists, a link that is absent) writes its line when it is made, and the line's event is the code's. The
/// failures are made by the EvaluationRuleFailures factories, so a line proves the factory logs through the logger it is given.
/// </summary>
public sealed class EvaluationLinksFailureLogTests
{
    private const string Store = "PlatformConfiguration";
    private static readonly Guid Subject = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid EvaluationId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private static EvaluationLinks Links(
        LinksLogger logger, bool evaluationExists, ICitedState cited, IEnumerable<EvaluationLinkConfiguration> existingLinks)
    {
        // A QualityNotNull, a type that attaches only at a data set (FDW-9589).
        var stored = new QualityNotNullEvaluationConfiguration { Id = EvaluationId, Name = "Slow", Domain = "Evaluation", Implementation = "QualityNotNull" };
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        evaluations
            .Setup(t => t.Get("Slow", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(evaluationExists
                ? GenericResult<IEvaluationImplementationConfiguration>.Success(stored)
                : GenericResult<IEvaluationImplementationConfiguration>.Success(null!));
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(existingLinks));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(Store)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var citations = new Mock<ICitedConfigurations>();
        citations
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(cited));
        return new EvaluationLinks(gateways.Object, evaluations.Object, citations.Object, Store, logger);
    }

    private static void ShouldBeRefusedWithItsLine(IGenericResult refused, LinksLogger logger, string code)
    {
        refused.IsFailure.ShouldBeTrue();
        refused.Code!.Name.ShouldBe(code);
        logger.Inner.Entries.ShouldHaveSingleItem().Event.Name.ShouldBe(OperationsResultCodes.ByName(code).Code);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task ASubjectKindThatIsNotKnownWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var attached = await Links(logger, true, CitedStates.Current, []).Attach("NoSuchKind", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationSubjectKindUnknown");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AnEvaluationWhoseTypeDoesNotAttachAtTheKindWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var attached = await Links(logger, true, CitedStates.Current, []).Attach("Connection", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationSubjectNotJudged");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AnEvaluationThatDoesNotExistWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var attached = await Links(logger, false, CitedStates.Current, []).Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationNotFound");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task ASubjectThatDoesNotExistWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var attached = await Links(logger, true, CitedStates.Absent, []).Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationSubjectNotFound");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task ASubjectThatWasRetiredWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var attached = await Links(logger, true, CitedStates.Retired, []).Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationSubjectRetired");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task ALinkThatExistsWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();
        var held = new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = Subject, EvaluationId = EvaluationId };

        var attached = await Links(logger, true, CitedStates.Current, [held]).Attach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(attached, logger, "EvaluationLinkExists");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task ALinkThatIsAbsentWritesItsLineWhenItIsRefused()
    {
        var logger = new LinksLogger();

        var detached = await Links(logger, true, CitedStates.Current, []).Detach("DataSet", Subject, "Slow", TestContext.Current.CancellationToken);

        ShouldBeRefusedWithItsLine(detached, logger, "EvaluationLinkAbsent");
    }

    // EvaluationLinks takes an ILogger<EvaluationLinks>; the shared CapturingLogger is an untyped ILogger, so this one hands every line to it.
    private sealed class LinksLogger : ILogger<EvaluationLinks>
    {
        public CapturingLogger Inner { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Inner.Log(logLevel, eventId, state, exception, formatter);
    }
}

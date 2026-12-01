using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// An evaluation's description lives in the descriptions table and not on <c>workflow.EvaluationConfiguration</c> (FDW-7205, a group of FDW-6208): the provider describes the evaluation in the unit of its save,
/// declares the description a read takes with the evaluation and a list searches (FDW-8146), and removes it with the evaluation. The text is kept under the Id of the domain row. The writer and the query
/// parts are strict stand-ins; <c>DescriptionServiceTests</c> and <c>DescriptionQueriesTests</c> cover what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class EvaluationDescriptionsTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-0000000007e1");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-0000000007e2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private EvaluationConfigurationProvider Provider()
        => new(
            NullLogger<EvaluationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "workflow", "Evaluation",
            _writer.Object, _queries.Object);

    private static EvaluationImplementationConfiguration Record(Guid id, string name, string? text = null)
        => new() { Id = id, Name = name, Description = text };

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteObserverTheListSearchAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<IEvaluationImplementationConfiguration>>();
        var declared = provider.ShouldBeAssignableTo<IConfigurationOwnText<IEvaluationImplementationConfiguration>>().ShouldNotBeNull();
        declared.DescriptionType.ShouldBe("Evaluation");
        declared.SearchedFields.ShouldBe(["Name"]);
        declared.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<IEvaluationImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheImplementationsMapperHasNoDescriptionSoNoReadSelectsTheColumnAndNoSaveWritesIt()
    {
        var mapper = PocoMapperCollection.ByName(nameof(EvaluationImplementationConfiguration));

        mapper.ShouldNotBeSameAs(PocoMapperCollection.NotFound);
        mapper.GetPropertyNames().ShouldNotContain("Description");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Pauses a schedule when three of its fires in a row failed")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedEvaluationIsDescribedUnderTheTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Evaluation", "Text", First, "ScheduleFailureLimit", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Provider().Written(Record(First, "ScheduleFailureLimit", text), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Evaluation", "Text", First, "ScheduleFailureLimit", "Pauses a schedule when three of its fires in a row failed", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(Record(First, "ScheduleFailureLimit", "Pauses a schedule when three of its fires in a row failed"), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    // A real provider over a store that holds one domain row, and the implementation read that answers its record: the read the base makes for one member by id.
    private EvaluationConfigurationProvider Holding(EvaluationImplementationConfiguration record)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<DomainConfiguration>>.Success(
                [new DomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Evaluation", Implementation = "Held" }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var implementation = new Mock<IImplementationConfigurationProvider<IEvaluationImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(record));
        var provider = new EvaluationConfigurationProvider(
            NullLogger<EvaluationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "workflow", "Evaluation", _writer.Object, _queries.Object);
        provider.Register("Held", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfOneEvaluationByIdTakesItsOwnDescription()
    {
        var record = Record(First, "ScheduleFailureLimit");
        _queries
            .Setup(q => q.OwnTexts("Evaluation", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string> { [record.Id] = "Pauses a schedule" }));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Description.ShouldBe("Pauses a schedule");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionReadFailsTheReadOfOneEvaluation()
    {
        var record = Record(First, "ScheduleFailureLimit");
        _queries
            .Setup(q => q.OwnTexts("Evaluation", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingAEvaluationRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Evaluation", First, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Provider().RemoveReferences(First, null!, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writer.VerifyAll();
    }
}

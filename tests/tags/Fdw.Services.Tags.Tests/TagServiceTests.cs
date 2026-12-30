using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tags.Abstractions;
using Fdw.Services.Tags.Configuration;
using Fdw.Services.Tags.Links;
using Fdw.Services.Tags.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tags.Tests;

/// <summary>The Tags service over stand-ins for the tag provider, the scope rule and the configuration gateway.</summary>
[Trait("Category", "Tags")]
public sealed class TagServiceTests
{
    private const string Store = "PlatformConfiguration";
    private static readonly Guid Thing = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid TagId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private readonly Mock<ITagConfigurationProvider> _tags = new();
    private readonly Mock<ITagScope> _scope = new();
    private readonly Mock<IConfigurationGateway> _gateway = new();
    private readonly Mock<ICitedConfigurations> _cited = new();
    private readonly List<IDataCommand> _written = [];

    private TagService Service() => Service(NullLogger<TagService>.Instance);

    private TagService Service(ILogger<TagService> logger)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(Store)).Returns(Result<IConfigurationGateway>.Succeeded(_gateway.Object));
        _gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));
        _scope
            .Setup(s => s.Allows(It.IsAny<TagDomainConfiguration>(), It.IsAny<ITaggableKind>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Current));
        return new TagService(_tags.Object, gateways.Object, _scope.Object, _cited.Object, Store, logger);
    }

    // What the service wrote to its log, with the level each line was written at (FDW-8856).
    private sealed class CapturingLogger : ILogger<TagService>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }

    private void NoTagNamed(string name)
        => _tags
            .Setup(t => t.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITagImplementationConfiguration>.NoValue());

    private void TheStoreIsDownReadingTheTag(string name)
        => _tags
            .Setup(t => t.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the store is down")));

    private void TheStoreIsDownReadingTheDomainRow(string name)
    {
        _tags
            .Setup(t => t.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITagImplementationConfiguration>.Succeeded(new TagImplementationConfiguration { Id = TagId, Name = name }));
        _tags
            .Setup(t => t.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the store is down")));
    }

    private void TagExists(string name, string ownerKind = "Tenant")
    {
        _tags
            .Setup(t => t.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITagImplementationConfiguration>.Succeeded(new TagImplementationConfiguration { Id = TagId, Name = name }));
        _tags
            .Setup(t => t.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<TagDomainConfiguration>>.Succeeded([new TagDomainConfiguration { Id = TagId, Name = name, OwnerKind = ownerKind, OwnerId = Guid.NewGuid() }]));
    }

    private void LinksOfTheThing(params DataSetTagConfiguration[] links)
        => _gateway
            .Setup(g => g.Execute<IEnumerable<DataSetTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DataSetTagConfiguration>>.Succeeded(links));

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkInsertsOneRowWhenTheTagIsNotOnTheThingYet()
    {
        TagExists("finance");
        LinksOfTheThing();

        var linked = await Service().Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsSuccess.ShouldBeTrue();
        _written.ShouldHaveSingleItem().ShouldBeOfType<ConfigurationSaveCommand<DataSetTagConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkRefusesAThingThatDoesNotExistAndWritesNothing()
    {
        TagExists("finance");
        LinksOfTheThing();
        var service = Service();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Thing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Absent));

        var linked = await service.Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        linked.Code!.Name.ShouldBe("TagThingNotFound");
        _written.ShouldBeEmpty();
    }

    // FDW-8397: conn.ConnectionTag holds no foreign key to conn.Connection, so a link to a connection Id nothing holds is refused here, by the connection domain's citation.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task LinkRefusesAConnectionThatDoesNotExistAndWritesNothing()
    {
        TagExists("finance");
        LinksOfTheThing();
        var service = Service();
        _cited
            .Setup(c => c.StateOf(It.Is<Citation>(citation => citation.Container == "conn.Connection"), Thing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Absent));

        var linked = await service.Link("Connection", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        linked.Code!.Name.ShouldBe("TagThingNotFound");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkRefusesAThingThatWasRetiredForItsOwnReasonAndWritesNothing()
    {
        TagExists("finance");
        LinksOfTheThing();
        var service = Service();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Thing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Retired));

        var linked = await service.Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        linked.Code!.Name.ShouldBe("TagThingRetired");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkAsksForTheThingTheKindDeclaresItCites()
    {
        TagExists("finance");
        LinksOfTheThing();
        var service = Service();

        await service.Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        _cited.Verify(c => c.StateOf(It.Is<Citation>(citation => citation.Container == "data.DataSet"), Thing, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkFailsWhenTheCitationCannotBeChecked()
    {
        TagExists("finance");
        LinksOfTheThing();
        var service = Service();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("gateway exploded")));

        var linked = await service.Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TagsAlreadyOnARetiredThingStillReadAndComeOffWithoutAskingWhetherItExists()
    {
        TagExists("finance");
        LinksOfTheThing(new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId });
        var service = Service();
        _cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), Thing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Retired));

        var tags = await service.TagsOf("DataSet", Thing, TestContext.Current.CancellationToken);
        var unlinked = await service.Unlink("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        tags.HasSucceeded(out var tagsValue).ShouldBeTrue();
        tagsValue.ShouldBe(["finance"]);
        unlinked.IsSuccess.ShouldBeTrue();
        _cited.Verify(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkRefusesATagTheThingAlreadyCarriesAndWritesNothing()
    {
        TagExists("finance");
        LinksOfTheThing(new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId });

        var linked = await Service().Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkWritesNothingWhenTheScopeRefuses()
    {
        TagExists("finance", "Workspace");
        LinksOfTheThing();
        var service = Service();
        _scope
            .Setup(s => s.Allows(It.IsAny<TagDomainConfiguration>(), It.IsAny<ITaggableKind>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(TagsResultCodes.ByName("TagNotInScope"), NullLogger.Instance, ResultDetails.Create("name", "finance")));

        var linked = await service.Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkRefusesAnUnknownKind()
    {
        var linked = await Service().Link("Banana", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task UnlinkRetiresTheLinkItFinds()
    {
        TagExists("finance");
        LinksOfTheThing(new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId });

        var unlinked = await Service().Unlink("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        unlinked.IsSuccess.ShouldBeTrue();
        _written.ShouldHaveSingleItem().ShouldBeOfType<ConfigurationRetireCommand>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task UnlinkFailsWhenTheThingDoesNotCarryTheTag()
    {
        TagExists("finance");
        LinksOfTheThing();

        var unlinked = await Service().Unlink("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        unlinked.IsFailure.ShouldBeTrue();
        _written.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Priority", "P0")]
    public async Task CreateRefusesABlankName(string name)
    {
        var created = await Service().Create(name, "Tenant", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.IsFailure.ShouldBeTrue();
        _tags.Verify(t => t.Save(It.IsAny<ITagImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task CreateRefusesANameLongerThanTheColumn()
    {
        var created = await Service().Create(new string('x', 101), "Tenant", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task CreateRefusesANameAnyScopeAlreadyHolds()
    {
        TagExists("finance", "Organization");

        var created = await Service().Create("finance", "Workspace", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.IsFailure.ShouldBeTrue();
        _tags.Verify(t => t.Save(It.IsAny<ITagImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-8856: asking whether a name is free is not a refusal, so it writes no line; the save that follows is the only thing the create does.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task CreateOfANewNameSavesAndWritesNoWarningOrErrorLine()
    {
        var logged = new CapturingLogger();
        var tag = new TagImplementationConfiguration { Id = TagId, Name = "rl-tag" };
        _tags
            .SetupSequence(t => t.Get("rl-tag", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITagImplementationConfiguration>.NoValue())
            .ReturnsAsync(Result<ITagImplementationConfiguration>.Succeeded(tag));
        _tags
            .Setup(t => t.Save(It.IsAny<ITagImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), "rl-tag", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _tags
            .Setup(t => t.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<TagDomainConfiguration>>.Succeeded(
                [new TagDomainConfiguration { Id = TagId, Name = "rl-tag", OwnerKind = "Tenant", OwnerId = Guid.NewGuid() }]));

        var created = await Service(logged).Create("rl-tag", "Tenant", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.IsSuccess.ShouldBeTrue();
        logged.Levels.ShouldAllBe(level => level < LogLevel.Warning);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task CreatePassesUpAFailedReadOfTheNameAndSavesNothing()
    {
        _tags
            .Setup(t => t.Get("rl-tag", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the store is down")));

        var created = await Service().Create("rl-tag", "Tenant", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.IsFailure.ShouldBeTrue();
        created.CurrentMessage.ShouldBe("the store is down");
        _tags.Verify(t => t.Save(It.IsAny<ITagImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task CreateOfAHeldNameAnswersNameTakenAndWritesItsLine()
    {
        var logged = new CapturingLogger();
        TagExists("finance", "Organization");

        var created = await Service(logged).Create("finance", "Workspace", Guid.NewGuid(), null, TestContext.Current.CancellationToken);

        created.Code!.Name.ShouldBe("TagNameTaken");
        logged.Levels.ShouldNotBeEmpty();
    }

    // FDW-8856: where a missing tag is a refusal, it is still TagNotFound and its Error line is still written.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task GetOfAMissingTagAnswersNotFoundAndWritesItsErrorLine()
    {
        var logged = new CapturingLogger();
        NoTagNamed("finance");

        var found = await Service(logged).Get("finance", TestContext.Current.CancellationToken);

        found.Code!.Name.ShouldBe("TagNotFound");
        logged.Levels.ShouldContain(LogLevel.Error);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkOfAMissingTagAnswersNotFoundAndWritesItsErrorLine()
    {
        var logged = new CapturingLogger();
        NoTagNamed("finance");

        var linked = await Service(logged).Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.Code!.Name.ShouldBe("TagNotFound");
        logged.Levels.ShouldContain(LogLevel.Error);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeleteOfAMissingTagAnswersNotFoundAndWritesItsErrorLine()
    {
        var logged = new CapturingLogger();
        NoTagNamed("finance");

        var deleted = await Service(logged).Delete("finance", TestContext.Current.CancellationToken);

        deleted.Code!.Name.ShouldBe("TagNotFound");
        logged.Levels.ShouldContain(LogLevel.Error);
    }

    // FDW-8951: a read that failed is the read's own failure, never "no tag of that name is visible".
    [Fact]
    [Trait("Priority", "P0")]
    public async Task GetPassesUpAFailedReadOfTheTagAndDoesNotAnswerNotFound()
    {
        var logged = new CapturingLogger();
        TheStoreIsDownReadingTheTag("finance");

        var found = await Service(logged).Get("finance", TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
        logged.Levels.ShouldNotContain(LogLevel.Error);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task GetPassesUpAFailedReadOfTheDomainRowAndDoesNotAnswerNotFound()
    {
        TheStoreIsDownReadingTheDomainRow("finance");

        var found = await Service().Get("finance", TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LinkPassesUpAFailedReadOfTheTagAndWritesNothing()
    {
        TheStoreIsDownReadingTheTag("finance");

        var linked = await Service().Link("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        linked.IsFailure.ShouldBeTrue();
        linked.CurrentMessage.ShouldBe("the store is down");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task UnlinkPassesUpAFailedReadOfTheTagAndWritesNothing()
    {
        TheStoreIsDownReadingTheTag("finance");

        var unlinked = await Service().Unlink("DataSet", Thing, "finance", TestContext.Current.CancellationToken);

        unlinked.IsFailure.ShouldBeTrue();
        unlinked.CurrentMessage.ShouldBe("the store is down");
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletePassesUpAFailedReadOfTheTagAndDeletesNothing()
    {
        TheStoreIsDownReadingTheTag("finance");

        var deleted = await Service().Delete("finance", TestContext.Current.CancellationToken);

        deleted.IsFailure.ShouldBeTrue();
        deleted.CurrentMessage.ShouldBe("the store is down");
        _tags.Verify(t => t.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThingsOfPassesUpAFailedReadOfTheTag()
    {
        TheStoreIsDownReadingTheTag("finance");

        var things = await Service().ThingsOf("DataSet", ["finance"], TestContext.Current.CancellationToken);

        things.IsFailure.ShouldBeTrue();
        things.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeleteRetiresTheLinksOfEveryKindBeforeTheTag()
    {
        TagExists("finance");
        var service = Service();
        _gateway
            .Setup(g => g.Execute<IEnumerable<DataSetTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DataSetTagConfiguration>>.Succeeded([new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId }]));
        _gateway
            .Setup(g => g.Execute<IEnumerable<PipelineTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<PipelineTagConfiguration>>.Succeeded([]));
        _gateway
            .Setup(g => g.Execute<IEnumerable<DataStoreTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DataStoreTagConfiguration>>.Succeeded([]));
        _gateway
            .Setup(g => g.Execute<IEnumerable<ConnectionTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ConnectionTagConfiguration>>.Succeeded([]));
        _gateway
            .Setup(g => g.Execute<IEnumerable<ScheduleTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ScheduleTagConfiguration>>.Succeeded([]));
        _gateway
            .Setup(g => g.Execute<IEnumerable<CalculationTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<CalculationTagConfiguration>>.Succeeded([]));
        _tags.Setup(t => t.Delete(TagId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        var deleted = await service.Delete("finance", TestContext.Current.CancellationToken);

        deleted.IsSuccess.ShouldBeTrue();
        _written.ShouldHaveSingleItem().ShouldBeOfType<ConfigurationRetireCommand>();
        _tags.Verify(t => t.Delete(TagId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ThingsOfKeepsOnlyThingsCarryingEveryNamedTag()
    {
        TagExists("finance");
        var other = Guid.NewGuid();
        LinksOfTheThing(
            new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId },
            new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = other, TagId = TagId });

        var things = await Service().ThingsOf("DataSet", ["finance"], TestContext.Current.CancellationToken);

        things.HasSucceeded(out var thingsValue).ShouldBeTrue();
        thingsValue.ShouldNotBeNull().OrderBy(id => id).ToArray().ShouldBe(new[] { Thing, other }.OrderBy(id => id).ToArray());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TagsByThingNamesTheTagsOfEveryThingInOneReadOfTheLinksAndOneOfTheTags()
    {
        var other = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
        var second = Guid.Parse("00000000-0000-0000-0000-0000000000d2");
        _tags
            .Setup(t => t.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<TagDomainConfiguration>>.Succeeded([
                new TagDomainConfiguration { Id = TagId, Name = "finance", OwnerKind = "Tenant", OwnerId = Guid.NewGuid() },
                new TagDomainConfiguration { Id = second, Name = "Audit", OwnerKind = "Tenant", OwnerId = Guid.NewGuid() },
            ]));
        LinksOfTheThing(
            new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = TagId },
            new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = Thing, TagId = second },
            new DataSetTagConfiguration { Id = Guid.NewGuid(), DataSetId = other, TagId = TagId });

        var byThing = await Service().TagsByThing("DataSet", TestContext.Current.CancellationToken);

        byThing.HasSucceeded(out var byThingValue).ShouldBeTrue();
        byThingValue![Thing].ShouldBe(["Audit", "finance"]);
        byThingValue[other].ShouldBe(["finance"]);
        _gateway.Verify(g => g.Execute<IEnumerable<DataSetTagConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
        _tags.Verify(t => t.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TagsByThingIsEmptyWhenNothingOfTheKindIsTagged()
    {
        LinksOfTheThing();

        var byThing = await Service().TagsByThing("DataSet", TestContext.Current.CancellationToken);

        byThing.HasSucceeded(out var byThingValue).ShouldBeTrue();
        byThingValue!.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TagsByThingRefusesAnUnknownKind()
    {
        var byThing = await Service().TagsByThing("Planet", TestContext.Current.CancellationToken);

        byThing.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task GetPassesACancelledTagReadUpAsCancelled()
    {
        _tags
            .Setup(t => t.Get("finance", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ITagImplementationConfiguration>());

        var tag = await Service().Get("finance", TestContext.Current.CancellationToken);

        tag.IsFailure.ShouldBeFalse();
        tag.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}

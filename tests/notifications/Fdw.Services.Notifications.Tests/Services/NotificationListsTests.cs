using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>
/// FDW-2931: the notification lists are what the store holds, with the number of enabled members of each. A store that holds none answers
/// none, and a store that cannot be read answers its failure, not an empty list. A list's description is not a column (FDW-7203): it is read from the descriptions
/// table, once for the lists the read made, and a description that cannot be read fails the read.
/// </summary>
public sealed class NotificationListsTests
{
    private static readonly Guid Oncall = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("11111111-0000-0000-0000-000000000002");

    // A reader that holds no description: every fill succeeds and leaves each list as it is.
    private static IDescriptionReader NoDescriptions()
    {
        var reader = new Mock<IDescriptionReader>(MockBehavior.Strict);
        reader
            .Setup(r => r.Fill("NotificationList", "Text", It.IsAny<IReadOnlyList<NotificationListConfiguration>>(),
                It.IsAny<Func<NotificationListConfiguration, Guid>>(), It.IsAny<Action<NotificationListConfiguration, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        return reader.Object;
    }

    // A reader that holds the texts given, put on each list through the reader's own Id and fill delegates.
    private static IDescriptionReader Descriptions(Dictionary<Guid, string> texts)
    {
        var reader = new Mock<IDescriptionReader>(MockBehavior.Strict);
        reader
            .Setup(r => r.Fill("NotificationList", "Text", It.IsAny<IReadOnlyList<NotificationListConfiguration>>(),
                It.IsAny<Func<NotificationListConfiguration, Guid>>(), It.IsAny<Action<NotificationListConfiguration, string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<NotificationListConfiguration>, Func<NotificationListConfiguration, Guid>, Action<NotificationListConfiguration, string>, CancellationToken>(
                (_, _, things, idOf, fill, _) =>
                {
                    foreach (var thing in things)
                    {
                        if (texts.TryGetValue(idOf(thing), out var text)) fill(thing, text);
                    }
                })
            .ReturnsAsync(Result.Succeeded());
        return reader.Object;
    }

    private static NotificationLists Create(
        IReadOnlyList<NotificationListConfiguration> lists, IReadOnlyList<NotificationListMemberConfiguration> members, bool membersFail = false)
        => Create(lists, members, NoDescriptions(), membersFail);

    private static NotificationLists Create(
        IReadOnlyList<NotificationListConfiguration> lists, IReadOnlyList<NotificationListMemberConfiguration> members, IDescriptionReader reader, bool membersFail = false)
        => Create(lists, members, reader, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, new Mock<IConfigurationGateway>(), membersFail);

    private static NotificationLists Create(
        IReadOnlyList<NotificationListConfiguration> lists, IReadOnlyList<NotificationListMemberConfiguration> members, IDescriptionReader reader,
        IDescriptionQueries queries, Mock<IConfigurationGateway> gateway, bool membersFail = false)
    {
        gateway.Setup(g => g.Execute<IEnumerable<NotificationListConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<NotificationListConfiguration>>.Succeeded(lists));
        gateway.Setup(g => g.Execute<IEnumerable<NotificationListMemberConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(membersFail
                ? Failure.From(new GenericMessage("the members table is down"))
                : Result<IEnumerable<NotificationListMemberConfiguration>>.Succeeded(members));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new NotificationLists(gateways.Object, "PlatformConfiguration", reader, queries, NullLogger<NotificationLists>.Instance);
    }

    private static NotificationListMemberConfiguration Member(Guid list, bool enabled)
        => new() { Id = Guid.NewGuid(), NotificationListId = list, Name = "m", Recipient = "r", RecipientType = "Email", IsEnabled = enabled };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AStoreThatHoldsNoListsAnswersNone()
    {
        var lists = Create([], []);

        var listed = await lists.List([], null, TestContext.Current.CancellationToken);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheListsAreInNameOrderEachWithItsEnabledMembers()
    {
        var lists = Create(
            [new NotificationListConfiguration { Id = Oncall, Name = "on-call", IsEnabled = true },
             new NotificationListConfiguration { Id = Finance, Name = "finance", IsEnabled = false }],
            [Member(Oncall, true), Member(Oncall, true), Member(Oncall, false), Member(Finance, true)],
            Descriptions(new Dictionary<Guid, string> { [Oncall] = "pages" }));

        var listed = await lists.List([], null, TestContext.Current.CancellationToken);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.Select(list => list.Name).ShouldBe(["finance", "on-call"]);
        listedValue![0].MemberCount.ShouldBe(1);
        listedValue![0].IsEnabled.ShouldBeFalse();
        listedValue![1].MemberCount.ShouldBe(2);
        listedValue![1].Description.ShouldBe("pages");
        listedValue![0].Description.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ADescriptionThatCannotBeReadFailsTheReadAndNamesTheReason()
    {
        var reader = new Mock<IDescriptionReader>(MockBehavior.Strict);
        reader
            .Setup(r => r.Fill("NotificationList", "Text", It.IsAny<IReadOnlyList<NotificationListConfiguration>>(),
                It.IsAny<Func<NotificationListConfiguration, Guid>>(), It.IsAny<Action<NotificationListConfiguration, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("language not stated")));
        var lists = Create([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }], [], reader.Object);

        var listed = await lists.List([], null, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        listed.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");

        // The refusal keeps its own code; the lists put no code of their own over it (FDW-10803).
        listed.Messages.ShouldNotContain(message => message.Code == "NOTIFICATION-71030");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheCallersTokenReachesTheDescriptionFill()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var reader = new Mock<IDescriptionReader>(MockBehavior.Strict);
        reader
            .Setup(r => r.Fill("NotificationList", "Text", It.IsAny<IReadOnlyList<NotificationListConfiguration>>(),
                It.IsAny<Func<NotificationListConfiguration, Guid>>(), It.IsAny<Action<NotificationListConfiguration, string>>(), cancelled.Token))
            .ReturnsAsync(Result.Succeeded());
        var lists = Create([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }], [], reader.Object);

        await lists.List([], null, cancelled.Token);

        reader.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AStoreThatCannotBeReadAnswersItsFailureNotAnEmptyList()
    {
        var lists = Create([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }], [], membersFail: true);

        var listed = await lists.List([], null, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
    }

    // FDW-7475: a cancelled read of the lists comes back as that cancel, never as ReadFailed (r512, FDW074), and nothing is read after it: the reader is strict.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACancelledReadOfTheListsPassesTheCancelUpAndReadsNoDescription()
    {
        var gateway = new Mock<IConfigurationGateway>();
        var lists = Create([], [], new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, gateway);
        gateway.Setup(g => g.Execute<IEnumerable<NotificationListConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<NotificationListConfiguration>>());

        var listed = await lists.List([], null, TestContext.Current.CancellationToken);

        listed.IsCancelled.ShouldBeTrue();
        listed.IsFailure.ShouldBeFalse();
        gateway.Verify(g => g.Execute<IEnumerable<NotificationListMemberConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ASearchIsInTheOneQueryThatReadsTheListsByTheNameAndByTheDescription()
    {
        var search = new DomainSearch("pager", Mock.Of<IFilterOperator>());
        var described = Mock.Of<IFilterNode>();
        var queries = new Mock<IDescriptionQueries>(MockBehavior.Strict);
        queries.Setup(q => q.Matching("Id", "NotificationList", It.Is<IReadOnlyList<string>>(types => types.Count == 0), search, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IFilterNode>>.Succeeded([described]));
        var gateway = new Mock<IConfigurationGateway>();
        IDataCommand? asked = null;
        var lists = Create([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }], [], NoDescriptions(), queries.Object, gateway);
        gateway.Setup(g => g.Execute<IEnumerable<NotificationListConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => asked = command)
            .ReturnsAsync(Result<IEnumerable<NotificationListConfiguration>>.Succeeded([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }]));

        var listed = await lists.List([Oncall], search, TestContext.Current.CancellationToken);

        listed.HasSucceeded(out _).ShouldBeTrue(listed.CurrentMessage);
        var root = asked.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        root.Nodes.OfType<FilterCondition>().Select(condition => condition.PropertyName).ShouldBe(["IsCurrent", "IsDeleted", "Id"]);
        var any = root.Nodes.OfType<FilterGroup>().ShouldHaveSingleItem();
        any.Nodes.OfType<FilterCondition>().ShouldHaveSingleItem().PropertyName.ShouldBe("Name");
        any.Nodes.ShouldContain(described);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ASearchWhoseDescriptionConditionCannotBeMadeFailsTheListAndReadsNoList()
    {
        var search = new DomainSearch("pager", Mock.Of<IFilterOperator>());
        var queries = new Mock<IDescriptionQueries>(MockBehavior.Strict);
        queries.Setup(q => q.Matching("Id", "NotificationList", It.IsAny<IReadOnlyList<string>>(), search, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("language not stated")));
        var gateway = new Mock<IConfigurationGateway>();
        var lists = Create([new NotificationListConfiguration { Id = Oncall, Name = "on-call" }], [], NoDescriptions(), queries.Object, gateway);

        var listed = await lists.List([], search, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        listed.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
        gateway.Verify(g => g.Execute<IEnumerable<NotificationListConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

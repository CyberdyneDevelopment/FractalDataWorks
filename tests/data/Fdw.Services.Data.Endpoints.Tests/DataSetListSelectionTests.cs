using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-8332: the data set list selects its ids in one query that reads no text, keeps those under the category asked for (a data set with no implementation
/// row is kept, since its category cannot be read), and composes only the page it shows. So a damaged data set fails only the page that holds it, and one off
/// the page is never read. The providers are strict: a read the test did not expect fails it.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataIntegrity")]
public sealed class DataSetListSelectionTests
{
    private static readonly Guid Finance = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Sports = Guid.Parse("00000000-0000-0000-0000-0000000000c2");

    private static readonly SimpleDataSetConfiguration Alpha = Simple("Alpha", Finance);
    private static readonly SimpleDataSetConfiguration Beta = Simple("Beta", Sports);
    private static readonly Guid Damaged = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new(MockBehavior.Strict);
    private readonly Mock<IDataSetRecordProvider> _records = new(MockBehavior.Strict);
    private readonly List<List<Guid>> _composed = [];
    private readonly List<ConfigurationReadOptions> _composedWith = [];

    private static SimpleDataSetConfiguration Simple(string name, Guid category) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Implementation = SimpleDataSetConfiguration.ImplementationName,
        CategoryId = category,
    };

    private static DomainQuery EveryMatch() => new(null, null, 0, int.MaxValue - 1, false, null);

    private static async IAsyncEnumerable<T> Stream<T>(List<T> rows)
    {
        foreach (var row in rows)
            yield return row;

        await Task.CompletedTask.ConfigureAwait(false);
    }

    // The query on the domain table selects these ids, in this order.
    private void Selects(List<Guid> ids) =>
        _records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<DataSetDomainConfiguration>>.Succeeded(new ConfigurationPage<DataSetDomainConfiguration>(query.Skip, query.Take, false, _ => Stream(ids.Select(id => new DataSetDomainConfiguration { Id = id, Name = id.ToString("N") }).ToList()))));

    // The set read of the categories answers the data sets that have an implementation row: never the damaged one.
    private void CategoriesRead() =>
        _dataSets
            .Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded([.. Known().Where(dataSet => ids.Contains(dataSet.Id))]));

    // The page read composes the data sets asked for; a damaged one on the page fails it, as the member page read does (SERVICES-91006).
    private void PagesCompose(List<IDataSetImplementationConfiguration> gone)
    {
        _dataSets
            .Setup(p => p.Get(It.IsAny<DomainQuery>(), ConfigurationLevels.RecordOnly, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback<DomainQuery, int, ConfigurationReadOptions, CancellationToken>((query, _, options, _) =>
            {
                _composed.Add([.. Asked(query)]);
                _composedWith.Add(options);
            })
            .ReturnsAsync((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) => Asked(query).Contains(Damaged)
                ? Failure.From(new Fdw.Messages.GenericMessage("A listed member has no implementation row"))
                : Result<ConfigurationPage<IDataSetImplementationConfiguration>>.Succeeded(new ConfigurationPage<IDataSetImplementationConfiguration>(
                    query.Skip, query.Take, false, _ => Stream(Known().Where(dataSet => Asked(query).Contains(dataSet.Id) && !gone.Contains(dataSet)).ToList()))));
    }

    private static List<IDataSetImplementationConfiguration> Known() => [Alpha, Beta];

    private static List<Guid> Asked(DomainQuery query) =>
        query.Filter?.Root is FilterCondition { Value: IEnumerable<object?> values } ? [.. values.OfType<Guid>()] : [];

    private DataSetListSelection Selector() => new(_dataSets.Object, _records.Object, NullLogger<DataSetListSelection>.Instance);

    private static async Task<List<Guid>> Ids(ConfigurationPage<IDataSetImplementationConfiguration> page)
    {
        var ids = new List<Guid>();
        await foreach (var dataSet in page.Items.WithCancellation(TestContext.Current.CancellationToken))
            ids.Add(dataSet.Id);
        return ids;
    }

    [Fact]
    public async Task ADamagedDataSetOnAnotherPageIsNeverComposedAndIsCounted()
    {
        Selects([Alpha.Id, Beta.Id, Damaged]);
        PagesCompose([]);

        var page = await Selector().Page(EveryMatch(), null, 0, 2, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Ids(pageValue.ShouldNotBeNull())).ShouldBe([Alpha.Id, Beta.Id]);
        pageValue.Total.ShouldBe(3);
        pageValue.HasMore.ShouldBeTrue();
        _composed.ShouldHaveSingleItem().ShouldBe([Alpha.Id, Beta.Id]);
        _dataSets.Verify(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ADamagedDataSetOnThePageFailsThatPage()
    {
        Selects([Alpha.Id, Beta.Id, Damaged]);
        PagesCompose([]);

        var page = await Selector().Page(EveryMatch(), null, 2, 2, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        _composed.ShouldHaveSingleItem().ShouldBe([Damaged]);
    }

    [Fact]
    public async Task OnlyThePageIsComposedAndWithTheOptionsTheListStates()
    {
        Selects([Alpha.Id, Beta.Id]);
        PagesCompose([]);

        var page = await Selector().Page(EveryMatch(), null, 1, 5, ConfigurationReadOptions.WithoutFilledMembers, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Ids(pageValue.ShouldNotBeNull())).ShouldBe([Beta.Id]);
        pageValue.HasMore.ShouldBeFalse();
        _composed.ShouldHaveSingleItem().ShouldBe([Beta.Id]);
        _composedWith.ShouldHaveSingleItem().ShouldBeSameAs(ConfigurationReadOptions.WithoutFilledMembers);
    }

    [Fact]
    public async Task ACategoryKeepsTheDataSetsUnderItAndADataSetWhoseCategoryCannotBeRead()
    {
        Selects([Alpha.Id, Beta.Id, Damaged]);
        CategoriesRead();
        PagesCompose([]);

        var page = await Selector().Page(EveryMatch(), [Finance], 0, 1, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Ids(pageValue.ShouldNotBeNull())).ShouldBe([Alpha.Id]);
        pageValue.Total.ShouldBe(2);
        pageValue.HasMore.ShouldBeTrue();
    }

    [Fact]
    public async Task UnderACategoryTheDataSetWhoseCategoryCannotBeReadFailsThePageThatShowsIt()
    {
        Selects([Alpha.Id, Beta.Id, Damaged]);
        CategoriesRead();
        PagesCompose([]);

        var page = await Selector().Page(EveryMatch(), [Finance], 1, 1, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        _composed.ShouldHaveSingleItem().ShouldBe([Damaged]);
    }

    [Fact]
    public async Task ADataSetDeletedBetweenTheReadsIsLeftOutOfThePageAndTheTotal()
    {
        Selects([Alpha.Id, Beta.Id]);
        PagesCompose([Beta]);

        var page = await Selector().Page(EveryMatch(), null, 0, 5, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Ids(pageValue.ShouldNotBeNull())).ShouldBe([Alpha.Id]);
        pageValue.Total.ShouldBe(1);
    }

    [Fact]
    public async Task APageBeyondTheKeptDataSetsComposesNothing()
    {
        Selects([Alpha.Id]);

        var page = await Selector().Page(EveryMatch(), null, 5, 5, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Ids(pageValue.ShouldNotBeNull())).ShouldBeEmpty();
        pageValue.Total.ShouldBe(1);
        pageValue.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task ASelectionWithATokenAlreadyCancelledEndsWithTheCodedCancelledResultAndAsksNoOne()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var page = await Selector().Page(EveryMatch(), null, 0, 5, ConfigurationReadOptions.Whole, source.Token);

        // FDW-6067: the cancel is built as a cancel, so it answers IsCancelled and not IsFailure.
        page.IsCancelled.ShouldBeTrue();
        page.IsFailure.ShouldBeFalse();
        page.Messages[^1].Code.ShouldBe("DATASETS-10010");
        _records.Verify(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASelectionCancelledWhileItIsReadEndsWithTheCodedCancelledResult()
    {
        using var source = new CancellationTokenSource();
        _records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .Returns(async (DomainQuery _, CancellationToken token) =>
            {
                await source.CancelAsync();
                token.ThrowIfCancellationRequested();
                return Failure.From(new Fdw.Messages.GenericMessage("not reached"));
            });

        var page = await Selector().Page(EveryMatch(), null, 0, 5, ConfigurationReadOptions.Whole, source.Token);

        // FDW-6067: the cancel is built as a cancel, so it answers IsCancelled and not IsFailure.
        page.IsCancelled.ShouldBeTrue();
        page.IsFailure.ShouldBeFalse();
        page.Messages[^1].Code.ShouldBe("DATASETS-10010");
    }

    // FDW-7070: a selection whose reading ends in a cancel (the store's, not the caller's token) passes that cancel up, and is not taken for every id.
    [Fact]
    public async Task ASelectionWhoseReadEndsInACancelPassesUpTheCancel()
    {
        _records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ConfigurationPage<DataSetDomainConfiguration>>.Succeeded(new ConfigurationPage<DataSetDomainConfiguration>(0, 10, false, EndsInACancel)));

        var page = await Selector().Page(EveryMatch(), null, 0, 5, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);

        page.IsCancelled.ShouldBeTrue();
        page.ResultCode().ShouldBe(CancelledResult.ResultCode);
        _composed.ShouldBeEmpty();
    }

    private static async IAsyncEnumerable<DataSetDomainConfiguration> EndsInACancel(Action<Result> end)
    {
        await Task.Yield();
        end(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
        yield break;
    }
}

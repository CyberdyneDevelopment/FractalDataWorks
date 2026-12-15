using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Descriptions.Tests;

/// <summary>
/// FDW-8143: how far a list search reaches into descriptions is the DescriptionSearchReach setting. A server that states none reaches everything, the declared
/// value; a read of it that fails, a value that is no reach, a language nobody stated and a comparison parts cannot answer each fail the search.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class DescriptionQueriesTests
{
    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IInheritedSettings> _settings = new(MockBehavior.Strict);
    private readonly Mock<IConfigurationGatewayProvider> _gateways = new(MockBehavior.Strict);

    private DescriptionQueries Queries(string? language = "en-US", bool authorization = true)
    {
        _writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(language is null
            ? GenericResult<string>.Failure(new GenericMessage("no language stated"))
            : GenericResult<string>.Success(language));
        var services = new ServiceCollection();
        // As the Settings service type registers it: built on IOrganizationScope, which only the authorization service type registers.
        services.AddScoped(provider =>
        {
            if (!authorization)
                provider.GetRequiredService<IOrganizationScope>();
            return _settings.Object;
        });
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new DescriptionQueries(
            _writer.Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, _gateways.Object, scopes, new Mock<IAuthenticationContextAccessor>().Object,
            DescriptionServiceTypes.ByName("Default"), "Description");
    }

    private void Stated(params string[] values) => _settings
        .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<IReadOnlyList<EffectiveSetting>>.Success(
            [.. values.Select(value => new EffectiveSetting(SettingDefinitions.DescriptionSearchReach, "String", null, value, SettingScope.PlatformLevel, null))]));

    private static Task<IGenericResult<IReadOnlyList<IFilterNode>>> Matching(DescriptionQueries queries, string match = "Contains") =>
        queries.Matching("Id", "DataSet", ["DataSetField"], new DomainSearch("premium", FilterOperators.ByName(match)), TestContext.Current.CancellationToken);

    private static bool Named(FilterCondition condition, string column) => string.Equals(condition.PropertyName, column, StringComparison.Ordinal);

    private static IReadOnlyList<string> ThingColumns(IGenericResult<IReadOnlyList<IFilterNode>> matched) =>
        [.. matched.Value!.Cast<IRelatedRowsFilter>().Select(node => node.KeyConditions.Single().RightField)];

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Names", "")]
    [InlineData("Own", "ThingId")]
    [InlineData("Everything", "ThingId,OwnerId")]
    public async Task TheStatedReachSaysWhichDescriptionsAreSearched(string reach, string columns)
    {
        Stated(reach);

        var matched = await Matching(Queries());

        matched.IsSuccess.ShouldBeTrue(matched.CurrentMessage);
        string.Join(",", ThingColumns(matched)).ShouldBe(columns);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AServerThatStatesNoReachSearchesEverything()
    {
        Stated();

        var matched = await Matching(Queries());

        ThingColumns(matched).ShouldBe(["ThingId", "OwnerId"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReachThatCannotBeReadFailsTheSearchAndTakesNoDeclaredValue()
    {
        _settings
            .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<EffectiveSetting>>.Failure(new GenericMessage("store unreachable")));

        var matched = await Matching(Queries());

        matched.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AHostWithNoAuthorizationServiceTypeFailsTheSearchWithACodeAndThrowsNothing()
    {
        var matched = await Matching(Queries(authorization: false));

        matched.IsFailure.ShouldBeTrue();
        matched.Messages[^1].Code.ShouldNotBeNull().ShouldEndWith("61402");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("DataSet,Description", true)]
    [InlineData("Pipeline", true)]
    [InlineData("DataSet", false)]
    [InlineData("DataSet,Description,Description", false)]
    public void AStoreThatHoldsASearchedTableDeclaresTheDescriptionContainerOnce(string declared, bool accepted)
    {
        Declares(declared.Split(','));

        var checkedStore = Queries().DeclaredBeside("PlatformConfiguration", "DataSet");

        checkedStore.IsSuccess.ShouldBe(accepted, checkedStore.CurrentMessage);
        if (!accepted)
            checkedStore.Messages[^1].Code.ShouldNotBeNull().ShouldEndWith("60345");
    }

    private void Declares(string[] names)
    {
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Containers).Returns([.. names.Select(name =>
        {
            var container = new Mock<IDataContainer>();
            container.Setup(c => c.Name).Returns(name);
            return container.Object;
        })]);
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns("PlatformConfiguration");
        store.Setup(s => s.Paths).Returns([path.Object]);
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns([store.Object]);
        _gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AValueThatIsNoReachFailsTheSearch()
    {
        Stated("Banana");

        var matched = await Matching(Queries());

        matched.IsFailure.ShouldBeTrue();
        matched.CurrentMessage.ShouldNotBeNull().ShouldContain("Banana");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASearchThatReachesDescriptionsFailsWhenNoLanguageIsStated()
    {
        Stated("Own");

        var matched = await Matching(Queries(language: null));

        matched.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AComparisonDescriptionPartsCannotAnswerIsRefused()
    {
        Stated("Own");

        var matched = await Matching(Queries(), "GreaterThan");

        matched.IsFailure.ShouldBeTrue();
        matched.Messages[^1].Code.ShouldBe("Descriptions-21408");
    }

    // FDW-8148: a condition on a record's own description reads no reach (the strict settings mock has no setup) and needs no authorization service type; the part
    // rules of a match hold: contains any part, starts with part 1, equal part 1 with no part 2.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Contains", false, false)]
    [InlineData("StartsWith", true, false)]
    [InlineData("Equal", true, true)]
    public async Task AConditionOnTheOwnDescriptionHoldsThePartRulesAndReadsNoReach(string match, bool firstPartOnly, bool noFurtherPart)
    {
        var described = await Queries(authorization: false).Describing("Id", "Role", new DomainSearch("premium", FilterOperators.ByName(match)), TestContext.Current.CancellationToken);

        var node = described.Value.ShouldBeAssignableTo<IRelatedRowsFilter>().ShouldNotBeNull();
        node.Negated.ShouldBeFalse();
        node.KeyConditions.ShouldBe(new[] { ("Id", "ThingId") });
        var conditions = node.TargetFilter.ShouldBeOfType<FilterGroup>().Nodes;
        conditions.OfType<FilterCondition>().Any(condition => Named(condition, "DescriptionType") && ((IEnumerable<object?>)condition.Value!).SequenceEqual(["Role"]))
            .ShouldBeTrue();
        conditions.OfType<FilterCondition>().Any(condition => Named(condition, "Text") && Equals(condition.Value, "premium")).ShouldBeTrue();
        conditions.OfType<FilterCondition>().Any(condition => Named(condition, "Ordinal")).ShouldBe(firstPartOnly);
        conditions.OfType<IRelatedRowsFilter>().Any(further => further.Negated).ShouldBe(noFurtherPart);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AConditionOnTheOwnDescriptionRefusesAComparisonPartsCannotAnswer()
    {
        var described = await Queries().Describing("Id", "Role", new DomainSearch("premium", FilterOperators.ByName("EndsWith")), TestContext.Current.CancellationToken);

        described.IsFailure.ShouldBeTrue();
        described.Messages[^1].Code.ShouldBe("Descriptions-21408");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AConditionOnTheOwnDescriptionFailsWhenNoLanguageIsStated()
    {
        var described = await Queries(language: null).Describing("Id", "Role", new DomainSearch("premium", FilterOperators.ByName("Contains")), TestContext.Current.CancellationToken);

        described.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARowReadWithoutTheGatheredColumnsFailsInPlaceOfShowingNoDescription()
    {
        var queries = Queries();
        var join = (await queries.OwnText("DataSet", "Id", TestContext.Current.CancellationToken)).Value.ShouldNotBeNull();

        var taken = await queries.Take(new Dictionary<string, object?>(StringComparer.Ordinal), join, "DataSet", Guid.NewGuid(), _ => { }, TestContext.Current.CancellationToken);

        taken.IsFailure.ShouldBeTrue();
        taken.Messages[^1].Code.ShouldBe("Descriptions-91401");
    }
}

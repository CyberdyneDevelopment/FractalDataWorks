using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Endpoints.TypeCollections;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.Tests;

/// <summary>
/// What the type-collection values route answers about a composition type and a join type is what the data set save rules do with it (FDW-8068), so an
/// editor that reads the answer offers only what a save accepts. Every option of the collections is held to it, under the names the editor reads.
/// </summary>
public sealed class DataSetOptionFactAgreementTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW8068")]
    public async Task EveryCompositionTypeAnswersWhatTheSourceCombinationRulesDecide()
    {
        var answered = await Answered(nameof(DataSetCompositionTypes), TestContext.Current.CancellationToken);

        answered.Keys.ShouldBe(DataSetCompositionTypes.All().Select(option => option.Name), ignoreOrder: true);
        foreach (var option in DataSetCompositionTypes.All())
        {
            var allowsMultipleSources = Answer(answered[option.Name], "allowsMultipleSources");
            var requiresJoins = Answer(answered[option.Name], "requiresJoins");
            var joined = SourceCombinationRules.Validate(TwoSources(option.Name, Join("Inner")), NullLogger.Instance);
            var unjoined = SourceCombinationRules.Validate(TwoSources(option.Name), NullLogger.Instance);

            Refused(joined, "DATASETS-20034").ShouldBe(!allowsMultipleSources, option.Name);
            if (!allowsMultipleSources)
            {
                // The rules refuse this way on two sources before they ask about joins, so only the member they read is left to hold.
                requiresJoins.ShouldBe(option.RequiresJoins, option.Name);
                continue;
            }

            joined.IsSuccess.ShouldBe(requiresJoins, option.Name);
            unjoined.IsSuccess.ShouldBe(!requiresJoins, option.Name);
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW8068")]
    public async Task EveryJoinTypeAnswersWhatTheJoinRulesDecide()
    {
        var answered = await Answered(nameof(JoinTypes), TestContext.Current.CancellationToken);

        answered.Keys.ShouldBe(JoinTypes.All().Select(option => option.Name), ignoreOrder: true);
        foreach (var option in JoinTypes.All())
        {
            var joinsSources = Answer(answered[option.Name], "joinsSources");
            var requiresConditions = Answer(answered[option.Name], "requiresConditions");
            var bare = JoinedDataSetRules.Validate(TwoSources("Join", Join(option.Name)), NullLogger.Instance);
            var paired = JoinedDataSetRules.Validate(TwoSources("Join", Join(option.Name, ("Status", "Status"))), NullLogger.Instance);

            joinsSources.ShouldBe(StatedJoinType.Joins(option), option.Name);
            Refused(bare, "DATASETS-20028").ShouldBe(!joinsSources, option.Name);
            if (!joinsSources)
            {
                // The rules refuse this type before they ask about column pairs, so only the member they read is left to hold.
                requiresConditions.ShouldBe(option.RequiresConditions, option.Name);
                continue;
            }

            bare.IsSuccess.ShouldBe(!requiresConditions, option.Name);
            paired.IsSuccess.ShouldBe(requiresConditions, option.Name);
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW8042")]
    public async Task TheKeyTypesAnsweredAsAllowedAreTheOnesARefusalLists()
    {
        var answered = await Answered(nameof(KeyTypes), TestContext.Current.CancellationToken);

        answered.Where(option => Answer(option.Value, "allowsDataSetKey")).Select(option => option.Key).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(AllowedDataSetKeyTypes.Listed().Split(", "));
    }

    // The route's answer for a collection, each option as the JSON a client receives.
    private static async Task<IReadOnlyDictionary<string, JsonElement>> Answered(string collectionName, CancellationToken cancellationToken)
    {
        var values = await new ValuesRoute().Values(collectionName, cancellationToken);

        values.HasSucceeded(out var valuesValue).ShouldBeTrue(values.CurrentMessage);
        return valuesValue.ShouldNotBeNull()
            .ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value, Web), StringComparer.Ordinal);
    }

    // A fact the answer leaves null is no boolean, and fails the test here.
    private static bool Answer(JsonElement option, string fact) => option.GetProperty(fact).GetBoolean();

    private static bool Refused(Result result, string code) => string.Equals(result.Code?.Code, code, StringComparison.Ordinal);

    private static CompoundDataSetConfiguration TwoSources(string combination, params DataSetJoinConfiguration[] joins) => new()
    {
        Name = "OrderCustomers",
        Implementation = "Compound",
        Fields = [new DataSetFieldConfiguration { Name = "Status" }],
        Sources = [Source("Orders"), Source("Customers")],
        SourceCombination = combination,
        Joins = [.. joins],
    };

    private static DataSetJoinConfiguration Join(string joinType, params (string Left, string Right)[] pairs) => new()
    {
        LeftSourceName = "Orders",
        RightSourceName = "Customers",
        JoinType = joinType,
        Columns = [.. pairs.Select(pair => new DataSetJoinColumnConfiguration { LeftFieldName = pair.Left, RightFieldName = pair.Right })],
    };

    private static DataSetSourceConfiguration Source(string name) => new()
    {
        Name = name,
        SourceName = name,
        Mappings = [new DataSetFieldMappingConfiguration { Id = Guid.CreateVersion7(), Name = "Status", LogicalFieldName = "Status", PhysicalFieldName = "status" }],
    };

    private sealed class ValuesRoute : ListTypeCollectionValuesEndpointBase
    {
        public ValuesRoute()
            : base(NullLogger<ListTypeCollectionValuesEndpointBase>.Instance)
        {
        }

        public Task<Result<List<TypeCollectionValueSummaryDto>>> Values(string collectionName, CancellationToken cancellationToken) =>
            LoadItems(new GetTypeCollectionValuesRequest { CollectionName = collectionName }, cancellationToken);
    }
}

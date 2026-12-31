using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// What <c>GET /datasets/types</c> answers about a kind is what the conversion does with a data set of that kind (FDW-7986): a kind it says converts is
/// never refused for its kind, and a kind it says does not is. Every kind in the collection is held to it, so a new one needs a stored configuration here.
/// </summary>
public sealed class DataSetConversionAgreementTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>> NoChains =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>();

    // A stored data set of each kind, with nothing in it: whatever else refuses it, only its kind is under test.
    private static readonly Dictionary<string, Func<IDataSetImplementationConfiguration>> Stored = new(StringComparer.Ordinal)
    {
        ["Simple"] = () => new SimpleDataSetConfiguration { Name = "Stored", Implementation = "Simple" },
        ["Compound"] = () => new CompoundDataSetConfiguration { Name = "Stored", Implementation = "Compound" },
        ["Federated"] = () => new FederatedDataSetConfiguration { Name = "Stored", Implementation = "Federated" },
        ["Graph"] = () => new GraphDataSetConfiguration { Name = "Stored", Implementation = "Graph" },
        ["Variation"] = () => new VariationDataSetConfiguration { Name = "Stored", Implementation = "Variation" },
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW7986")]
    public async Task TheConversionRefusesForItsKindExactlyTheKindsTheTypesRouteSaysDoNotConvert()
    {
        var answered = await new TypesRoute().Items(TestContext.Current.CancellationToken);

        answered.HasSucceeded(out var answeredValue).ShouldBeTrue(answered.CurrentMessage);
        var kinds = answeredValue.ShouldNotBeNull();
        kinds.ShouldNotBeEmpty();
        foreach (var kind in kinds)
        {
            Stored.ShouldContainKey(kind.TypeName, $"the kind {kind.TypeName} has no stored configuration here, so nothing holds its conversion to its answer");
            RefusedForItsKind(Stored[kind.TypeName](), kind.TypeName).ShouldBe(
                !kind.ConvertsToGraph, $"{kind.TypeName}: the types route answers convertsToGraph {kind.ConvertsToGraph}, and the conversion decides otherwise");
        }
    }

    // The conversion as the convert route runs it: a joined data set through its own, any other through the one-source one.
    private static bool RefusedForItsKind(IDataSetImplementationConfiguration stored, string kind)
    {
        var converted = stored is IJoinedDataSetConfiguration joined
            ? JoinedToGraph.Convert(joined, 100, NoChains, NullLogger.Instance)
            : SimpleToGraph.Convert(stored, 100, [], NullLogger.Instance);
        if (converted.IsSuccess)
            return false;

        return string.Equals(converted.Code?.Code, "DATASETS-20041", StringComparison.Ordinal)
            || converted.CurrentMessage.ShouldNotBeNull().Contains($"its kind {kind}", StringComparison.Ordinal);
    }

    private sealed class TypesRoute : ListDataSetTypesEndpointBase
    {
        public TypesRoute()
            : base(NullLogger<ListDataSetTypesEndpointBase>.Instance)
        {
        }

        public Task<Result<List<DataSetTypeSummaryPayload>>> Items(CancellationToken cancellationToken) => LoadItems(cancellationToken);
    }
}

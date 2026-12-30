using System;
using System.Collections.Generic;
using System.Linq;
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
/// What <c>GET /datasets/types</c> answers about the stand-ins of a kind is what the stand-in and sample routes do with a data set of that kind (FDW-10240): they
/// refuse it exactly when the answer is false, so a client that reads the answer sends no request that is refused for its kind.
/// </summary>
public sealed class DataSetStandInAgreementTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW10240")]
    public async Task TheStandInRoutesRefuseExactlyTheKindsTheTypesRouteSaysTakeNone()
    {
        var answered = await new TypesRoute().Items(TestContext.Current.CancellationToken);

        answered.IsSuccess.ShouldBeTrue(answered.CurrentMessage);
        var kinds = answered.ShouldHaveSucceeded().ShouldNotBeNull();
        foreach (var kind in kinds)
        {
            // The rule reads the kind of the data set and nothing else of it, so any stored shape carries it.
            var stored = new SimpleDataSetConfiguration { Name = "Stored", Implementation = kind.TypeName };
            DataSetFieldAccess.AllowStandIns(stored, NullLogger<DataSetStandInAgreementTests>.Instance).IsSuccess.ShouldBe(kind.FieldsTakeStandIns, $"the stand-ins of a whole data set of the kind {kind.TypeName}");
            DataSetFieldAccess.AllowStandIns(stored, "Id", NullLogger<DataSetStandInAgreementTests>.Instance).IsSuccess.ShouldBe(kind.FieldsTakeStandIns, $"the stand-in of one field of the kind {kind.TypeName}");
        }

        kinds.Single(kind => string.Equals(kind.TypeName, "Graph", StringComparison.Ordinal)).FieldsTakeStandIns.ShouldBeFalse();
        kinds.Single(kind => string.Equals(kind.TypeName, "Simple", StringComparison.Ordinal)).FieldsTakeStandIns.ShouldBeTrue();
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

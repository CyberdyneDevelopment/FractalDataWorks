using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A query that claims its rows holds them only inside a unit of work, whose commands run on its own transaction (FDW-9487, FDW-9626).
/// Sent to a gateway on its own, every entry that runs it refuses it before it reaches a connection, where the lock would end with the
/// statement and protect nothing.
/// </summary>
public sealed class ClaimOutsideAUnitTests
{
    private static readonly DataStoreTarget Target = new("PlatformConfiguration", "data", "DataSet");

    private static ConfigurationGateway Gateway()
        => new("PlatformConfiguration", new NoConnection(), new ConfigurationSchema(), logger: null, cache: null, options: null,
            authenticationContextAccessor: null, publisher: null);

    private static QueryCommand<object> Query(bool claims) => new() { ClaimsRows = claims };

    public static TheoryData<string> Entries => ["Execute<T>", "Execute", "Execute(rowType)", "OpenRecordSource"];

    private static async Task<IGenericResult> Run(string entry, QueryCommand<object> query)
        => entry switch
        {
            "Execute<T>" => await Gateway().Execute<object>(query, Target, TestContext.Current.CancellationToken),
            "Execute" => await Gateway().Execute(query, Target, TestContext.Current.CancellationToken),
            "Execute(rowType)" => await Gateway().Execute(query, Target, typeof(object), TestContext.Current.CancellationToken),
            "OpenRecordSource" => await Gateway().OpenRecordSource(query, Target, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, "not a gateway entry of this test"),
        };

    [Theory]
    [MemberData(nameof(Entries))]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimSentToTheGatewayOnItsOwnIsRefused(string entry)
    {
        var refused = await Run(entry, Query(claims: true));

        refused.IsFailure.ShouldBeTrue();
        refused.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62042");
    }

    [Theory]
    [MemberData(nameof(Entries))]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AQueryThatClaimsNothingIsNotRefusedAsAClaim(string entry)
        => (await Run(entry, Query(claims: false))).Messages.Select(message => message.Code).ShouldNotContain("DATAABSTRACTIONS-62042");

    private sealed class NoConnection : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        public Task<IGenericResult<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<IGenericConnection>>(GenericResult<IGenericConnection>.Failure(new GenericMessage("no connection in this test")));

        public Task<IGenericResult<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<Fdw.Abstractions.IGenericService>>(GenericResult<Fdw.Abstractions.IGenericService>.Failure(new GenericMessage("no connection in this test")));
    }
}

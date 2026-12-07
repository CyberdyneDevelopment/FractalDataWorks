using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The mover of one kind in the promotion scenarios (FDW-8982): what the data set and data store movers of <c>Fdw.Services.Data</c> are to the service, with the
/// decisions of the item stated by the scenario. It reads the item's spec as its package's mover reads the item, and its move writes into the unit it is given.
/// </summary>
/// <param name="kind">The kind it moves.</param>
/// <param name="items">What the scenario states about each item, by id.</param>
/// <param name="store">The unit's store, told which workspace each prepared item moves to.</param>
internal sealed class PromotionTestMover(
    IWorkspaceResourceKind kind, IReadOnlyDictionary<Guid, PromotionItemSpec> items, PromotionUnitStore store) : IWorkspaceResourceMover
{
    /// <inheritdoc />
    public IWorkspaceResourceKind Kind => kind;

    /// <inheritdoc />
    public Task<IGenericResult<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        var spec = items[request.ItemId];
        store.Destination(spec.Id, request.Target.Id, kind.Name);
        return Task.FromResult(GenericResult<IPreparedMove>.Success(new Prepared(spec)));
    }

    private sealed class Prepared(PromotionItemSpec spec) : IPreparedMove
    {
        public string Label => spec.Name;

        public IReadOnlyList<PromotionDependency> Reaches => spec.Reaches;

        public IReadOnlyList<IGenericResult> Refusals => spec.Refusals;

        public async Task<IGenericResult> Move(ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            if (spec.MoveFailure is { } failure)
                return failure;

            var written = await unit.Write(
                new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [spec.Id], markDeleted: false),
                new DataStoreTarget(WorkspacePromotionScenario.Store, WorkspacePromotionScenario.Path, PromotionUnitStore.MovedContainer),
                cancellationToken).ConfigureAwait(false);
            return written.IsFailure ? written : GenericResult.Success();
        }
    }
}

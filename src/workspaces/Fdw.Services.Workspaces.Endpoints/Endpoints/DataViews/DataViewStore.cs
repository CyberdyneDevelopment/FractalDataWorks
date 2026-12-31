using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Finds a data view and answers the questions every endpoint in this group asks about one.</summary>
internal static class DataViewStore
{
    /// <summary>The data view under this name, or nothing when there is none.</summary>
    /// <remarks>A variation a workspace owns is not a data view (its owner is a workspace), so a name that reaches one answers nothing.</remarks>
    /// <param name="variations">The variation provider.</param>
    /// <param name="name">The view's name.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IDataSetVariationImplementationConfiguration?>> Find(
        IDataSetVariationConfigurationProvider variations, string name, CancellationToken ct)
    {
        var found = await variations.Get(name, ct).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is { VariationKind: VariationKinds.DataView }
            ? found
            : Result<IDataSetVariationImplementationConfiguration?>.NoValue();
    }

    /// <summary>The name of the view this one is a view of, or null when it is a view of a data set.</summary>
    /// <param name="variations">The variation provider.</param>
    /// <param name="view">The view.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<string?>> ParentName(
        IDataSetVariationConfigurationProvider variations, IDataSetVariationImplementationConfiguration view, ILogger logger, CancellationToken ct)
    {
        if (view.ParentVariationId is not { } parentId) return Result<string?>.NoValue();

        var parent = await variations.Get(parentId, ct).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue)) return parent.PassUp<string?>();

        return parentValue is { } found
            ? Result<string?>.Succeeded(found.Name)
            : DataSetVariationChain.Invalid<string?>(logger, view.Name, "its parent view no longer exists");
    }

    /// <summary>The name of a view built on this one, or nothing when none is.</summary>
    /// <remarks>One query on the variation table by parent; it reads no further than the first row.</remarks>
    /// <param name="variations">The variation provider.</param>
    /// <param name="parentId">The logical id of the view that may have views built on it.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<string?>> FirstDependent(
        IDataSetVariationConfigurationProvider variations, Guid parentId, CancellationToken ct)
    {
        var page = await variations.Get(
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterCondition
                    {
                        PropertyName = nameof(DataSetVariationDomainConfiguration.ParentVariationId),
                        Operator = FilterOperators.ByName("Equal"),
                        Value = parentId,
                    },
                },
                null, 0, 1, false, null),
            ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue)) return page.PassUp<string?>();

        await foreach (var row in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
            return Result<string?>.Succeeded(row.Name);

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<string?>()
            : Result<string?>.NoValue();
    }

    /// <summary>Refuses a caller who is not the user who saved the view.</summary>
    /// <param name="authContext">The signed-in caller.</param>
    /// <param name="view">The view a change or a delete is asked of.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    [ReturnsResultCodes(90001, 100007)]
    internal static Result OwnedByCaller(
        IAuthenticationContextAccessor authContext, IDataSetVariationImplementationConfiguration view, ILogger logger)
    {
        if (authContext.Current is not { } caller || !Guid.TryParse(caller.UserId, out var userId))
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), logger, ResultDetails.Create("name", view.Name, "reason", "no signed-in user"));
        }

        return view.OwnerUserId == userId
            ? Result.Succeeded()
            : Failure.From(WorkspacesResultCodes.ByName("DataViewWriteNotPermitted"), logger, ResultDetails.Create("name", view.Name, "reason", "only the user who saved it may change or delete it"));
    }
}

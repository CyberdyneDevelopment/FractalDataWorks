using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Reads data set variations: every one, or the ones a workspace owns.</summary>
/// <remarks>One domain query on the variation table: nothing is composed, so it costs one read however many there are.</remarks>
public static class DataSetVariationQueries
{
    private const int AllRows = int.MaxValue - 1;

    /// <summary>The variations the workspace owns, as domain rows.</summary>
    /// <param name="variations">The variation provider.</param>
    /// <param name="workspaceId">The logical id of the owning workspace.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<DataSetVariationDomainConfiguration>>> OwnedBy(
        IDataSetVariationConfigurationProvider variations, Guid workspaceId, CancellationToken ct)
        => Read(
            variations,
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterCondition
                    {
                        PropertyName = nameof(DataSetVariationDomainConfiguration.OwnerWorkspaceId),
                        Operator = FilterOperators.ByName("Equal"),
                        Value = workspaceId,
                    },
                },
                null, 0, AllRows, false, null),
            ct);

    /// <summary>Every variation, as domain rows, whoever owns it.</summary>
    /// <param name="variations">The variation provider.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<DataSetVariationDomainConfiguration>>> All(
        IDataSetVariationConfigurationProvider variations, CancellationToken ct)
        => Read(variations, new DomainQuery(null, null, 0, AllRows, false, null), ct);

    /// <summary>The variation the workspace owns under this name, or nothing when it owns none.</summary>
    /// <param name="variations">The variation provider.</param>
    /// <param name="workspaceId">The logical id of the owning workspace.</param>
    /// <param name="variationName">The name the workspace knows the variation by.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <remarks>
    /// One query on the variation table, by the owner and the name, so nothing parses the variation's key. A variation
    /// shadows an attached data set of the same name; creating one refuses a name any data set already has, so the two
    /// never meet.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<DataSetVariationDomainConfiguration?>> Named(
        IDataSetVariationConfigurationProvider variations, Guid workspaceId, string variationName, CancellationToken ct)
    {
        var page = await variations.Get(
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterGroup
                    {
                        Operator = LogicalOperator.And,
                        Nodes =
                        [
                            new FilterCondition
                            {
                                PropertyName = nameof(DataSetVariationDomainConfiguration.OwnerWorkspaceId),
                                Operator = FilterOperators.ByName("Equal"),
                                Value = workspaceId,
                            },
                            new FilterCondition
                            {
                                PropertyName = nameof(DataSetVariationDomainConfiguration.VariationName),
                                Operator = FilterOperators.ByName("Equal"),
                                Value = variationName,
                            },
                        ],
                    },
                },
                null, 0, 1, false, null),
            ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue)) return page.PassUp<DataSetVariationDomainConfiguration?>();

        await foreach (var row in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
            return Result<DataSetVariationDomainConfiguration?>.Succeeded(row);

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<DataSetVariationDomainConfiguration?>()
            : Result<DataSetVariationDomainConfiguration?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<DataSetVariationDomainConfiguration>>> Read(
        IDataSetVariationConfigurationProvider variations, DomainQuery query, CancellationToken ct)
    {
        var page = await variations.Get(query, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue)) return page.PassUp<IReadOnlyList<DataSetVariationDomainConfiguration>>();

        var rows = new List<DataSetVariationDomainConfiguration>();
        await foreach (var row in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
            rows.Add(row);

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<IReadOnlyList<DataSetVariationDomainConfiguration>>()
            : Result<IReadOnlyList<DataSetVariationDomainConfiguration>>.Succeeded(rows);
    }
}

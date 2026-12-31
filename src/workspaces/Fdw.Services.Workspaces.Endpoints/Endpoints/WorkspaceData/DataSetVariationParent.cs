using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Resolves what a new view is a view of: a data set by name, or a view of the same workspace by name, whose root data set
/// it then shares (FDW-1032).
/// </summary>
/// <remarks>
/// A view's parent is a data set or another view, never anything else. A view of a view names its parent view; the data set
/// it varies is the parent's, so a request that names both must name the same one. The chain may not pass
/// <see cref="DataSetVariationChain.MaxDepth"/> views, the new one included.
/// </remarks>
internal static class DataSetVariationParent
{
    /// <summary>Resolves the base of the view a request describes.</summary>
    /// <param name="dataSets">The data set provider.</param>
    /// <param name="variations">The variation provider.</param>
    /// <param name="workspace">The workspace that will own the view.</param>
    /// <param name="request">The create request.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The root data set and parent, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<DataSetVariationBase>> Resolve(
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        IWorkspaceImplementationConfiguration workspace,
        CreateDataSetVariationRequest request,
        ILogger logger,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ParentName))
        {
            var named = await dataSets.Get(request.BaseDataSetName, ct).ConfigureAwait(false);
            return Based(named, null, request.BaseDataSetName, logger);
        }

        var parent = await DataSetVariationQueries.Named(variations, workspace.Id, request.ParentName, ct).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue)) return parent.PassUp<DataSetVariationBase>();
        if (parentValue is not { } row)
            return DataSetVariationChain.Invalid<DataSetVariationBase>(logger, request.Name, $"'{request.ParentName}' is not a view of workspace '{workspace.Name}'");

        var ancestors = await DataSetVariationChain.Ancestors(variations, row.ParentVariationId, request.ParentName, logger, ct).ConfigureAwait(false);
        if (!ancestors.HasSucceeded(out var ancestorsValue)) return ancestors.PassUp<DataSetVariationBase>();
        if (ancestorsValue!.Count + 2 > DataSetVariationChain.MaxDepth)
            return DataSetVariationChain.Invalid<DataSetVariationBase>(logger, request.Name, $"a chain of views holds at most {DataSetVariationChain.MaxDepth}, and this one would hold more");

        var main = await dataSets.Get(row.BaseDataSetId, ct).ConfigureAwait(false);
        var based = Based(main, row, request.ParentName, logger);
        if (!based.HasSucceeded(out var basedValue) || string.IsNullOrWhiteSpace(request.BaseDataSetName)) return based;

        return string.Equals(basedValue!.Main.Name, request.BaseDataSetName, StringComparison.OrdinalIgnoreCase)
            ? based
            : DataSetVariationChain.Invalid<DataSetVariationBase>(logger, request.Name, $"baseDataSetName '{request.BaseDataSetName}' is not the data set of its parent '{request.ParentName}'");
    }

    [ReturnsResultCodes(20005, 30004, 91010)]
    [ReturnsCodesOfArgument(nameof(main))]
    private static Result<DataSetVariationBase> Based(
        Result<IDataSetImplementationConfiguration> main, DataSetVariationDomainConfiguration? parent, string named, ILogger logger)
    {
        if (!main.HasSucceeded(out var mainValue)) return main.PassUp<DataSetVariationBase>();

        // A variation is a data set too (FDW-3638), but the base is always the root data set: a view of a view names its parent view.
        if (mainValue is IDataSetVariationImplementationConfiguration)
            return DataSetVariationChain.Invalid<DataSetVariationBase>(logger, named, "it is itself a variation; name it as the parent view, not as the base data set");

        return mainValue is { } found
            ? Result<DataSetVariationBase>.Succeeded(new DataSetVariationBase(found, parent))
            : Failure.From(WorkspacesResultCodes.ByName("DataSetNotVisible"), logger, ResultDetails.Create("dataSet", named));
    }
}

using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// The resource labels the attach endpoint gave in 1.8.0, for the constructor that still takes an <see cref="IDataSetConfigurationProvider"/> (FDW-9321): the label of a data set and
/// of a data view, read through the same sources the owning package registers now. Any other kind answers no label, as it did.
/// </summary>
internal static class ReleaseOneEightResourceLabels
{
    /// <summary>Makes the label service of the two kinds 1.8.0 labelled.</summary>
    /// <param name="dataSets">Reads the data sets whose names label a data set resource.</param>
    /// <param name="variations">Reads the variations whose names label a data view resource.</param>
    /// <returns>The label service.</returns>
    internal static IWorkspaceSubjectLabels Of(IDataSetConfigurationProvider dataSets, IDataSetVariationConfigurationProvider variations) =>
        new WorkspaceSubjectLabels([new DataSetSubjectLabelSource(() => dataSets), new DataViewSubjectLabelSource(() => variations)], logger: null);
}

using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// The subject labels the note endpoints gave in 1.8.0, for the constructors that still take an <see cref="IDataSetConfigurationProvider"/> (FDW-9147): the label of a data set
/// and of a workspace, read through the same sources the packages register now. Any other kind answers no label, as it did.
/// </summary>
internal static class ReleaseOneEightNoteSubjectLabels
{
    /// <summary>Makes the label service of the two kinds 1.8.0 labelled.</summary>
    /// <param name="workspaces">Reads the workspaces whose names label a workspace subject.</param>
    /// <param name="dataSets">Reads the data sets whose names label a data set subject.</param>
    /// <returns>The label service.</returns>
    internal static IWorkspaceSubjectLabels Of(IWorkspaceConfigurationProvider workspaces, IDataSetConfigurationProvider dataSets) =>
        new WorkspaceSubjectLabels([new WorkspaceSubjectLabelSource(workspaces), new DataSetSubjectLabelSource(() => dataSets)], logger: null);
}

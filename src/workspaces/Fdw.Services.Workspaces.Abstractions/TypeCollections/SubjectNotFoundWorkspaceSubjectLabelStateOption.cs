using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The subject's kind states a label and the owning package found no subject with that id.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceSubjectLabelStates), "SubjectNotFound")]
public sealed class SubjectNotFoundWorkspaceSubjectLabelStateOption : WorkspaceSubjectLabelStateBase
{
    /// <summary>Initializes a new instance of the <see cref="SubjectNotFoundWorkspaceSubjectLabelStateOption"/> class.</summary>
    public SubjectNotFoundWorkspaceSubjectLabelStateOption() : base("SubjectNotFound")
    {
    }
}

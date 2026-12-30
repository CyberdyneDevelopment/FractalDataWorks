using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Whether the caller may read what the items of a type hold: the rows of a data set, the file of a document.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemQuestions), "Read")]
public sealed class ReadItemsQuestion : WorkspaceItemQuestionBase
{
    /// <summary>Initializes a new instance of the <see cref="ReadItemsQuestion"/> class.</summary>
    public ReadItemsQuestion()
        : base("Read", "the caller neither owns it, holds a membership that may read them, nor holds workspaces:query or workspaces/{id}:query")
    {
    }

    /// <inheritdoc />
    public override bool Grants(WorkspaceItemRights rights) => rights.MayRead;

    /// <inheritdoc />
    /// <remarks>Rows keep their own code: the query route turns it into its own 404 (WorkspaceNotReadable).</remarks>
    public override string RefusalCode(bool views) => views ? "WorkspaceReadNotPermitted" : "WorkspaceNotVisible";
}

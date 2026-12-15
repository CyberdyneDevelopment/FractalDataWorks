using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Lists an organization's requirements in a status, across every node, oldest due first.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "ListRequirementsByStatus", RestrictToCurrentCompilation = true)]
public sealed class ListRequirementsByStatusCommand : DocumentRecordCommandBase<System.Collections.Generic.IReadOnlyList<IRecordRequirement>>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public ListRequirementsByStatusCommand()
        : base("ListRequirementsByStatus")
    {
        OrganizationId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="ListRequirementsByStatusCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="status">The status to list, or null for every status.</param>
    public ListRequirementsByStatusCommand(Guid organizationId, string? status)
        : base("ListRequirementsByStatus")
    {
        OrganizationId = organizationId;
        Status = status;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the status to list, or null for every status.</summary>
    public string? Status { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(OrganizationProblem(OrganizationId));
}

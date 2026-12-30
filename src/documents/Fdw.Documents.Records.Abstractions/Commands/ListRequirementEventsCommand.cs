using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Lists the steps taken on a requirement, oldest first.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "ListRequirementEvents", RestrictToCurrentCompilation = true)]
public sealed class ListRequirementEventsCommand : DocumentRecordCommandBase<System.Collections.Generic.IReadOnlyList<IRequirementEvent>>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public ListRequirementEventsCommand()
        : base("ListRequirementEvents")
    {
        OrganizationId = Guid.Empty;
        RequirementId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="ListRequirementEventsCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirementId">The requirement's public id.</param>
    public ListRequirementEventsCommand(Guid organizationId, Guid requirementId)
        : base("ListRequirementEvents")
    {
        OrganizationId = organizationId;
        RequirementId = requirementId;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the requirement's public id.</summary>
    public Guid RequirementId { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(OrganizationProblem(OrganizationId), IdProblem(RequirementId, "RecordRequirement"));
}

using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>
/// Saves a requirement and appends the event that moved it in one unit, and raises the revision (FDW-9032): a status move and its history
/// cannot part.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "MoveRequirement", RestrictToCurrentCompilation = true)]
public sealed class MoveRequirementCommand : DocumentRecordCommandBase<long>, IRevisedDocumentRecordCommand
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public MoveRequirementCommand()
        : base("MoveRequirement")
    {
        OrganizationId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="MoveRequirementCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirement">The requirement as it is after the move.</param>
    /// <param name="step">The step that moved it.</param>
    /// <param name="expectedRevision">The organization's revision the caller read.</param>
    public MoveRequirementCommand(Guid organizationId, IRecordRequirement? requirement, IRequirementEvent? step, long expectedRevision)
        : base("MoveRequirement")
    {
        OrganizationId = organizationId;
        Requirement = requirement;
        Step = step;
        ExpectedRevision = expectedRevision;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the requirement as it is after the move.</summary>
    public IRecordRequirement? Requirement { get; }

    /// <summary>Gets the event that moved it.</summary>
    public IRequirementEvent? Step { get; }

    /// <summary>Gets the organization's revision the caller read.</summary>
    public long ExpectedRevision { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(
            OrganizationProblem(OrganizationId),
            EntityProblem(Requirement, entity => entity.Id, "RecordRequirement"),
            RequirementProblem(Requirement),
            EntityProblem(Step, entity => entity.Id, "RequirementEvent"),
            RecordRequirementEventCommand.EventProblem(Step),
            Requirement is not null && Step is not null && Requirement.Id != Step.RequirementId ? "the event is about another requirement than the one saved" : null,
            RevisionProblem(ExpectedRevision));
}

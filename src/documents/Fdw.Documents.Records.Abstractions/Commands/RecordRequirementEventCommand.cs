using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Records a step taken on a requirement. A history entry changes no record, so it raises no revision; it answers true once recorded.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "RecordRequirementEvent", RestrictToCurrentCompilation = true)]
public sealed class RecordRequirementEventCommand : DocumentRecordCommandBase<bool>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public RecordRequirementEventCommand()
        : base("RecordRequirementEvent")
    {
        OrganizationId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="RecordRequirementEventCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="step">The step.</param>
    public RecordRequirementEventCommand(Guid organizationId, IRequirementEvent? step)
        : base("RecordRequirementEvent")
    {
        OrganizationId = organizationId;
        Step = step;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the step.</summary>
    public IRequirementEvent? Step { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(OrganizationProblem(OrganizationId), EntityProblem(Step, entity => entity.Id, "RequirementEvent"), EventProblem(Step));

    /// <summary>Says what is wrong with an event: the requirement, the outcome, who did it and when must be given.</summary>
    /// <returns>The problem, or null.</returns>
    internal static string? EventProblem(IRequirementEvent? step) =>
        step is null
            ? null
            : First(
                IdProblem(step.RequirementId, "RecordRequirement"),
                TextProblem(step.Outcome, "event outcome"),
                TextProblem(step.By, "event doer"),
                TimeProblem(step.At, "event time"));
}

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>
/// Lists an organization's requirements that are in any of the statuses named, across all its records, earliest due first (FDW-9032).
/// Which statuses are open is the application's word, so the caller names them.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "ListOrganizationRequirements", RestrictToCurrentCompilation = true)]
public sealed class ListOrganizationRequirementsCommand : DocumentRecordCommandBase<IReadOnlyList<IRecordRequirement>>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public ListOrganizationRequirementsCommand()
        : base("ListOrganizationRequirements")
    {
        OrganizationId = Guid.Empty;
        Statuses = [];
    }

    /// <summary>Initializes a new instance of the <see cref="ListOrganizationRequirementsCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="statuses">The statuses to list.</param>
    /// <param name="dueOnOrBefore">The latest due date to list, or null for any (requirements with no due date are listed only then).</param>
    /// <param name="skip">The rows to skip.</param>
    /// <param name="take">The rows to take.</param>
    public ListOrganizationRequirementsCommand(Guid organizationId, IReadOnlyList<string> statuses, DateOnly? dueOnOrBefore, int skip, int take)
        : base("ListOrganizationRequirements")
    {
        OrganizationId = organizationId;
        Statuses = statuses;
        DueOnOrBefore = dueOnOrBefore;
        Skip = skip;
        Take = take;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the statuses to list.</summary>
    public IReadOnlyList<string> Statuses { get; }

    /// <summary>Gets the latest due date to list, or null for any.</summary>
    public DateOnly? DueOnOrBefore { get; }

    /// <summary>Gets the rows to skip.</summary>
    public int Skip { get; }

    /// <summary>Gets the rows to take.</summary>
    public int Take { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(
            OrganizationProblem(OrganizationId),
            Statuses.Count == 0 ? "no status is named" : null,
            Statuses.Any(string.IsNullOrWhiteSpace) ? "a status named is blank" : null,
            PageProblem(Skip, Take));
}

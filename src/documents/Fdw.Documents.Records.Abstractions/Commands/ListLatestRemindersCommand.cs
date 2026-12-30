using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Lists an organization's latest reminders, newest first.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "ListLatestReminders", RestrictToCurrentCompilation = true)]
public sealed class ListLatestRemindersCommand : DocumentRecordCommandBase<System.Collections.Generic.IReadOnlyList<IReminderEntry>>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public ListLatestRemindersCommand()
        : base("ListLatestReminders")
    {
        OrganizationId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="ListLatestRemindersCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="take">How many to list, at least one.</param>
    public ListLatestRemindersCommand(Guid organizationId, int take)
        : this(organizationId, 0, take)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ListLatestRemindersCommand"/> class that lists a page.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="skip">The rows to skip, at least zero.</param>
    /// <param name="take">How many to list, at least one.</param>
    public ListLatestRemindersCommand(Guid organizationId, int skip, int take)
        : base("ListLatestReminders")
    {
        OrganizationId = organizationId;
        Skip = skip;
        Take = take;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the rows to skip, at least zero.</summary>
    public int Skip { get; }

    /// <summary>Gets how many to list, at least one.</summary>
    public int Take { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(OrganizationProblem(OrganizationId), PageProblem(Skip, Take));
}

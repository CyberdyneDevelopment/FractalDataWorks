using System;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>One step taken on a requirement: an approval, a denial, a comment, a hold or a status move; what was done, by whom, when and why.</summary>
public interface IRequirementEvent
{
    /// <summary>Gets the entry's public id: a UUIDv7 the application set, never generated for it.</summary>
    Guid Id { get; }

    /// <summary>Gets the public id of the requirement the step was taken on.</summary>
    Guid RequirementId { get; }

    /// <summary>Gets what was done, a code the application defines (for example Approved, Denied, Commented or Held).</summary>
    string Outcome { get; }

    /// <summary>Gets when it was done.</summary>
    DateTimeOffset At { get; }

    /// <summary>Gets who did it, as the application records a person.</summary>
    string By { get; }

    /// <summary>Gets the public id of the user who did it, or null when it was done by no signed-in user.</summary>
    Guid? ByUserId { get; }

    /// <summary>Gets the comment given with the step, or null when none was given.</summary>
    string? Comment { get; }
}

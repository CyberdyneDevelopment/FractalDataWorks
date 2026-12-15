using System;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>
/// A document a record node is expected to have (FDW-3395), and the document that satisfies it once there is one.
/// </summary>
/// <remarks>Which documents a kind of node requires is the organization's requirement rules (document configuration).</remarks>
public interface IRecordRequirement
{
    /// <summary>Gets the requirement's public id: a UUIDv7 the application set, never generated for it.</summary>
    Guid Id { get; }

    /// <summary>Gets the public id of the record node that has the requirement.</summary>
    Guid RecordId { get; }

    /// <summary>Gets the document type expected.</summary>
    string ExpectedDocumentType { get; }

    /// <summary>Gets the public id of the document that satisfies the requirement, or null while none does.</summary>
    Guid? SatisfiedBy { get; }

    /// <summary>Gets the public id of the <see cref="IRequirementRuleDefinition"/> the requirement came from, or null for one set on the node by hand.</summary>
    Guid? RuleId { get; }

    /// <summary>Gets the requirement's status, a code the application defines (for example Open, Waiting, Held or Met).</summary>
    string Status { get; }

    /// <summary>Gets the date the requirement is due by, or null when it has none.</summary>
    DateTimeOffset? DueDate { get; }
}

using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A value copied from a record into a new document of a type, on the wire.</summary>
public sealed record DocumentTypeCopyRulePayload : IDocumentTypeCopyRule
{
    /// <inheritdoc />
    public string FromRecordAttribute { get; init; } = string.Empty;

    /// <inheritdoc />
    public string ToDocumentAttribute { get; init; } = string.Empty;

    /// <summary>Copies a list of copy rules.</summary>
    /// <param name="rules">The rules.</param>
    /// <returns>The copies.</returns>
    public static IReadOnlyList<DocumentTypeCopyRulePayload> From(IReadOnlyList<IDocumentTypeCopyRule> rules) =>
        rules.Select(rule => new DocumentTypeCopyRulePayload { FromRecordAttribute = rule.FromRecordAttribute, ToDocumentAttribute = rule.ToDocumentAttribute }).ToList();
}

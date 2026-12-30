using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions.Abstractions;

/// <summary>
/// The description of one allowed value of a QualityInReferenceSet evaluation: what the value means, in the words of whoever stated it (FDW-6208, kept through
/// FDW-9497). Its owner is the evaluation. Read by whoever holds <c>evaluations:read</c>, the permission its owner's own description asks.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionTypes), OptionName)]
public sealed class QualityInReferenceSetValueDescriptionType : DescriptionTypeBase
{
    /// <summary>The type's name, which the evaluation provider writes and reads the values' descriptions under.</summary>
    public const string OptionName = "QualityInReferenceSetValue";

    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetValueDescriptionType"/> class.</summary>
    public QualityInReferenceSetValueDescriptionType()
        : base(OptionName, "evaluations:read", hasOwner: true)
    {
    }
}

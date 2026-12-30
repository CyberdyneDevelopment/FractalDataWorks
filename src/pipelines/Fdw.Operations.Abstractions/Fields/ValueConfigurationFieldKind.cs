using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>One value: a number, text, true or false, a date or time, or one of the field's choices.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationFieldKinds), "Value")]
public sealed class ValueConfigurationFieldKind : ConfigurationFieldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ValueConfigurationFieldKind"/> class.</summary>
    public ValueConfigurationFieldKind()
        : base("Value", "One value: a number, text, true or false, a date or time, or one of the field's choices.", isList: false, hasFields: false, hasReference: false)
    {
    }
}

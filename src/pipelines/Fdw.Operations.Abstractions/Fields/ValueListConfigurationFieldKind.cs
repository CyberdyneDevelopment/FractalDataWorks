using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>A list of values, stated as an array; each is one of the field's choices when it lists any.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationFieldKinds), "ValueList")]
public sealed class ValueListConfigurationFieldKind : ConfigurationFieldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ValueListConfigurationFieldKind"/> class.</summary>
    public ValueListConfigurationFieldKind()
        : base("ValueList", "A list of values, stated as an array; each is one of the field's choices when it lists any.", isList: true, hasFields: false, hasReference: false)
    {
    }
}

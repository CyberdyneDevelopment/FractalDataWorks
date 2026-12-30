using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>The Id of another item, which the field's reference says: the domain, the route a picker lists it from, and the types it may be.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationFieldKinds), "Reference")]
public sealed class ReferenceConfigurationFieldKind : ConfigurationFieldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ReferenceConfigurationFieldKind"/> class.</summary>
    public ReferenceConfigurationFieldKind()
        : base("Reference", "The Id of another item, which the field's reference says: the domain, the route a picker lists it from, and the types it may be.", isList: false, hasFields: false, hasReference: true)
    {
    }
}

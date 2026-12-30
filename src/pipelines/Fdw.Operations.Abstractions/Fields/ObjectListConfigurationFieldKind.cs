using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>A list of objects, stated as an array; each has the fields the field lists.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationFieldKinds), "ObjectList")]
public sealed class ObjectListConfigurationFieldKind : ConfigurationFieldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ObjectListConfigurationFieldKind"/> class.</summary>
    public ObjectListConfigurationFieldKind()
        : base("ObjectList", "A list of objects, stated as an array; each has the fields the field lists.", isList: true, hasFields: true, hasReference: false)
    {
    }
}

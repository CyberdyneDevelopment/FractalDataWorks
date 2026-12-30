using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>The kinds of a configuration field of an evaluation or policy type (FDW-9675): Value, ValueList, ObjectList and Reference.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ConfigurationFieldKindBase), typeof(IConfigurationFieldKind), typeof(ConfigurationFieldKinds))]
public abstract partial class ConfigurationFieldKinds : TypeCollectionBase<ConfigurationFieldKindBase, IConfigurationFieldKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}

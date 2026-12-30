using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>What a Reference field of an evaluation or policy type points at (FDW-9675): an evaluation, a notification rule, a pipeline or a schedule.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ConfigurationReferenceDomainBase), typeof(IConfigurationReferenceDomain), typeof(ConfigurationReferenceDomains))]
public abstract partial class ConfigurationReferenceDomains : TypeCollectionBase<ConfigurationReferenceDomainBase, IConfigurationReferenceDomain>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}

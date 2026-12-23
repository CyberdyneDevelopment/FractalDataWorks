using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Multitenancy;

/// <summary>
/// The tenant implementations: Global, Normal and System. The meaning that <c>IsGlobal</c> and <c>IsSelectable</c> stored on every tenant row before FDW-9986 is the
/// implementation's, looked up by the name the row's <c>Implementation</c> holds. A name that is no option is <c>NotFound</c>: the caller fails, and none is assumed.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(TenantImplementationBase), typeof(ITenantImplementation), typeof(TenantImplementations))]
public abstract partial class TenantImplementations : TypeCollectionBase<TenantImplementationBase, ITenantImplementation>
{
}

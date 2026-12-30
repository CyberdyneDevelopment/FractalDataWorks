using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>The kinds of principal a definition can name (FDW-9034): a person, a role or an address.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PrincipalKindBase), typeof(IPrincipalKind), typeof(PrincipalKinds))]
public abstract partial class PrincipalKinds : TypeCollectionBase<PrincipalKindBase, IPrincipalKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}

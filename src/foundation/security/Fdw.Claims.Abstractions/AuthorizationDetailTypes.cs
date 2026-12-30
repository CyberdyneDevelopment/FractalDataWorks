using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The RFC 9396 authorization detail types a token may carry (FDW-9646). A host adds its own as options of this collection; a detail whose type
/// is not among them is refused, never read as reaching nothing or everything.
/// </summary>
[TypeCollection(typeof(AuthorizationDetailTypeBase), typeof(IAuthorizationDetailType), typeof(AuthorizationDetailTypes))]
public abstract partial class AuthorizationDetailTypes : TypeCollectionBase<AuthorizationDetailTypeBase, IAuthorizationDetailType>
{
}

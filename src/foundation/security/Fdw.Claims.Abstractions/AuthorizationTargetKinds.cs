using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The kinds of authorization target (FDW-9711): how a value a request states (an item key, a release, a repository) is resolved into the values an
/// RFC 9396 detail type is matched against (the tenant that holds it). A host adds its own as options of this collection; an
/// <see cref="AuthorizationTargetAttribute.Kind"/> that is not among them stops the host at registration.
/// </summary>
[TypeCollection(typeof(AuthorizationTargetKindBase), typeof(IAuthorizationTargetKind), typeof(AuthorizationTargetKinds))]
public abstract partial class AuthorizationTargetKinds : TypeCollectionBase<AuthorizationTargetKindBase, IAuthorizationTargetKind>
{
}

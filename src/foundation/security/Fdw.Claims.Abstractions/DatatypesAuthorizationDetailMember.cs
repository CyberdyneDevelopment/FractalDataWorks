using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>The RFC 9396 <c>datatypes</c> member of an authorization detail (section 2.2).</summary>
[TypeOption(typeof(AuthorizationDetailMembers), "datatypes")]
public sealed class DatatypesAuthorizationDetailMember : AuthorizationDetailMemberBase
{
    /// <summary>Initializes a new instance of the <see cref="DatatypesAuthorizationDetailMember"/> class.</summary>
    public DatatypesAuthorizationDetailMember() : base("datatypes") { }

    /// <inheritdoc />
    public override IReadOnlyList<string> ValuesOf(AuthorizationDetail detail) => detail.Datatypes;
}

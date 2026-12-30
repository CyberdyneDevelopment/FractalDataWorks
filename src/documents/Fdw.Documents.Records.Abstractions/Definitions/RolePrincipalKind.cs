using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A role: the value is the code of the role, whoever holds it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PrincipalKinds), "Role", RestrictToCurrentCompilation = true)]
public sealed class RolePrincipalKind : PrincipalKindBase
{
    /// <summary>Initializes a new instance of the <see cref="RolePrincipalKind"/> class.</summary>
    public RolePrincipalKind()
        : base("Role", "A role: the value is the code of the role, whoever holds it.")
    {
    }
}

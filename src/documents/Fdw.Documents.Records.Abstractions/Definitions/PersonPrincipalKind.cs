using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A person: the value is the id of the user.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PrincipalKinds), "Person", RestrictToCurrentCompilation = true)]
public sealed class PersonPrincipalKind : PrincipalKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PersonPrincipalKind"/> class.</summary>
    public PersonPrincipalKind()
        : base("Person", "A person: the value is the id of the user.")
    {
    }
}

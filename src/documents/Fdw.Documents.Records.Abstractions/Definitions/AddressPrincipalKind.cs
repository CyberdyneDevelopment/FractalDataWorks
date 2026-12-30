using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>An address the application sends to directly: the value is the address.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PrincipalKinds), "Address", RestrictToCurrentCompilation = true)]
public sealed class AddressPrincipalKind : PrincipalKindBase
{
    /// <summary>Initializes a new instance of the <see cref="AddressPrincipalKind"/> class.</summary>
    public AddressPrincipalKind()
        : base("Address", "An address the application sends to directly: the value is the address.")
    {
    }
}

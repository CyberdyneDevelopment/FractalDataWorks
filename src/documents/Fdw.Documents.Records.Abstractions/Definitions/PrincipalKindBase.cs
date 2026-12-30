using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>The base of the options of <see cref="PrincipalKinds"/> (FDW-9034).</summary>
[ExcludeFromCodeCoverage]
public abstract class PrincipalKindBase : TypeOptionBase<PrincipalKindBase>, IPrincipalKind
{
    /// <summary>Initializes the sentinel the collection answers for an unknown name.</summary>
    protected PrincipalKindBase()
        : base(0, "NotFound")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PrincipalKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="description">What the kind is.</param>
    protected PrincipalKindBase(string name, string description)
        : base(name, $"PrincipalKinds:{name}", name, description, "PrincipalKind")
    {
    }
}

using System;
using System.Collections.Generic;

namespace Fdw.Services.Abstractions;

/// <summary>
/// A service type, service type collection or endpoint collection that builds domain configuration providers, and declares each one so the host
/// checks at start that the domain could attach its implementations (FDW-8314).
/// </summary>
public interface IAttachesAtStart
{
    /// <summary>Gets the services, each a domain configuration provider this owner builds, that its collection resolves and checks at start.</summary>
    IReadOnlyList<Type> AttachedAtStart { get; }

    /// <summary>Gets a value indicating whether this owner's Register has run.</summary>
    /// <remarks>
    /// A collection asks only the owners whose Register ran. An option the host never registered (a collection that registers the one option its
    /// configuration chooses holds the others without registering them) registered none of the providers it declares, so asking the host for them refuses a start that is sound.
    /// </remarks>
    bool Registered { get; }
}

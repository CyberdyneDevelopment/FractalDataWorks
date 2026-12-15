using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;

namespace Fdw.Services.Authentication.SignIns;

/// <summary>
/// Declares the tuning values of the buffered log of sign-ins (FDW-9639), which both the authentication steps' registration and the ApiKey type's register: how
/// many sign-ins wait to be written and how long the host's stop waits for them. A host overrides either at registration with
/// <see cref="ServiceTypeDefaults.Override"/>; a value declared nowhere stops registration with a coded line.
/// </summary>
public class SignInLogOption : ITypeOption, IDeclaresDefaults
{
    /// <summary>The key of how many sign-ins wait to be written before a sign-in waits for room (the writer's rule is Wait); at least 1.</summary>
    public const string SignInQueueCapacity = "SignInQueueCapacity";

    /// <summary>The key of how long, in seconds, the host's stop waits for the sign-ins it holds to be written; at least 1.</summary>
    public const string SignInDrainSeconds = "SignInDrainSeconds";

    private static readonly IReadOnlyDictionary<string, object> Declared =
        ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal), (SignInQueueCapacity, 1000), (SignInDrainSeconds, 10));

    /// <inheritdoc/>
    public string Name => "SignInLog";

    /// <inheritdoc/>
    public string Category => "Authentication";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}

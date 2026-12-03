using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;

namespace Fdw.Services.Authentication.Abstractions.Recheck;

/// <summary>
/// Declares whether a credential is compared, after it is issued, with the endings of its holder's sign-ins (FDW-8503).
/// </summary>
/// <remarks>
/// The field is also the name of a Boolean setting (<c>SettingDefinitions</c>): a server setting row states the value and wins; where there
/// is no row the value declared here applies, which a host overrides at registration with <see cref="ServiceTypeDefaults.Override"/>. A
/// value declared nowhere is a coded failure, never a stand-in.
/// </remarks>
public class AccessRecheckOption : ITypeOption, IDeclaresDefaults
{
    /// <summary>The setting and default field: whether a credential is compared with its holder's ended sign-ins after it is issued.</summary>
    public const string RecheckAccessAfterIssue = "RecheckAccessAfterIssue";

    private static readonly IReadOnlyDictionary<string, object> Declared =
        ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal), (RecheckAccessAfterIssue, true));

    /// <summary>Gets the option the comparison resolves its default from.</summary>
    public static AccessRecheckOption Instance { get; } = new();

    /// <summary>Initializes a new instance of the <see cref="AccessRecheckOption"/> class.</summary>
    public AccessRecheckOption()
    {
    }

    /// <inheritdoc/>
    public string Name => "AccessRecheck";

    /// <inheritdoc/>
    public string Category => "Authentication";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}

using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Declares whether a pipeline run may use a table that is not a recorded container of its data store (FDW-7988).
/// </summary>
/// <remarks>
/// The field is also the name of a setting (<c>SettingDefinitions</c>) with two values, <see cref="Allowed"/> and <see cref="Refused"/>. The server's row states it,
/// and a tenant's row states its own where the server has not locked it; where no row states it the value declared here applies, which a host overrides at
/// registration with <see cref="ServiceTypeDefaults.Override"/>. The declared value is <see cref="Allowed"/>: a run looks a table that is not recorded up on the
/// store's connection when a step first needs it, and holds it for that run only. Whether the connection CAN look a table up is its own discovery choice; this
/// setting says whether a run MAY. A value declared nowhere is a coded failure, never a stand-in.
/// </remarks>
public class UnrecordedContainerOption : ITypeOption, IDeclaresDefaults
{
    /// <summary>The setting and default field: whether a run may use a table that is not recorded.</summary>
    public const string UnrecordedContainersInRuns = "UnrecordedContainersInRuns";

    /// <summary>The value that lets a run use a table that is not recorded.</summary>
    public const string Allowed = "Allowed";

    /// <summary>The value that keeps a run to recorded containers.</summary>
    public const string Refused = "Refused";

    private static readonly IReadOnlyDictionary<string, object> Declared =
        ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal), (UnrecordedContainersInRuns, Allowed));

    /// <summary>Gets the option the policy resolves its default from.</summary>
    public static UnrecordedContainerOption Instance { get; } = new();

    /// <summary>Initializes a new instance of the <see cref="UnrecordedContainerOption"/> class.</summary>
    public UnrecordedContainerOption()
    {
    }

    /// <inheritdoc/>
    public string Name => "UnrecordedContainer";

    /// <inheritdoc/>
    public string Category => "Data";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}

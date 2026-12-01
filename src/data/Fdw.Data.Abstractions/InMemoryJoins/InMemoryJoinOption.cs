using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Declares whether a join run in memory ignores case when it matches text (FDW-8053; Mike, 2026-11-27: each server configures this).
/// </summary>
/// <remarks>
/// The field is also the name of a Boolean setting (<c>SettingDefinitions</c>): a server setting row states the value and wins; where there is no row the value declared here
/// applies, which a host overrides at registration with <see cref="ServiceTypeDefaults.Override"/>. The declared value is true: a join in memory then answers as the same join
/// does in a store whose collation ignores case, as SQL Server's usual one does. A join a database runs follows that database's collation and is not governed by this setting.
/// A value declared nowhere is a coded failure, never a stand-in.
/// </remarks>
public class InMemoryJoinOption : ITypeOption, IDeclaresDefaults
{
    /// <summary>The setting and default field: whether a join run in memory ignores case when it matches text.</summary>
    public const string InMemoryJoinIgnoresCase = "InMemoryJoinIgnoresCase";

    private static readonly IReadOnlyDictionary<string, object> Declared =
        ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal), (InMemoryJoinIgnoresCase, true));

    /// <summary>Gets the option the policy resolves its default from.</summary>
    public static InMemoryJoinOption Instance { get; } = new();

    /// <summary>Initializes a new instance of the <see cref="InMemoryJoinOption"/> class.</summary>
    public InMemoryJoinOption()
    {
    }

    /// <inheritdoc/>
    public string Name => "InMemoryJoin";

    /// <inheritdoc/>
    public string Category => "Data";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}

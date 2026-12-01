using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;
using Fdw.Services.Settings;

namespace Fdw.Services.Data;

/// <summary>
/// Declares what happens, where no setting states it, when a caller who is no member of the owner writes an owned path or container that the
/// owner's workspace rule lets them write (FDW-7990).
/// </summary>
/// <remarks>
/// The field is also the name of the setting <see cref="SettingDefinitions.DataStoreOwnerNonMemberWrite"/>: the value in force for the owner's
/// tenant, set there or for the platform, wins; where the platform sets none the value declared here applies, which a host overrides at
/// registration with <see cref="ServiceTypeDefaults.Override"/>. The values are the options of <see cref="DataStoreNonMemberWrites"/>. The
/// declared value is <c>Record</c>: nobody who writes today loses that access, and a change to a workspace's data by someone outside it is on
/// the record, as the platform administrator's override is.
/// </remarks>
public class DataStoreOwnerWriteOption : ITypeOption, IDeclaresDefaults
{
    private static readonly IReadOnlyDictionary<string, object> Declared = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [SettingDefinitions.DataStoreOwnerNonMemberWrite] = "Record",
    };

    /// <summary>Gets the option the default is resolved from.</summary>
    public static DataStoreOwnerWriteOption Instance { get; } = new();

    /// <summary>Initializes a new instance of the <see cref="DataStoreOwnerWriteOption"/> class.</summary>
    public DataStoreOwnerWriteOption()
    {
    }

    /// <inheritdoc/>
    public string Name => "DataStoreOwnerWrite";

    /// <inheritdoc/>
    public string Category => "DataStore";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}

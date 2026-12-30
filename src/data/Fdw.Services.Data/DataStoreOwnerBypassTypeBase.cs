using Fdw.Collections;
using Fdw.Operations.Abstractions.Audit;

namespace Fdw.Services.Data;

/// <summary>The base of the ways past an item's owner that are recorded (FDW-7990).</summary>
public abstract class DataStoreOwnerBypassTypeBase : TypeOptionBase<DataStoreOwnerBypassTypeBase>, IDataStoreOwnerBypassType
{
    private readonly string _level;

    /// <summary>Initializes a new instance of the <see cref="DataStoreOwnerBypassTypeBase"/> class.</summary>
    /// <param name="name">The option's name.</param>
    /// <param name="changeKindPrefix">What the change kinds begin with.</param>
    /// <param name="standingKindPrefix">What the change kinds of standing given begin with.</param>
    /// <param name="level">The name of the administrative level the record is filed at.</param>
    protected DataStoreOwnerBypassTypeBase(string name, string changeKindPrefix, string standingKindPrefix, string level)
        : base(name)
    {
        ChangeKindPrefix = changeKindPrefix;
        StandingKindPrefix = standingKindPrefix;
        _level = level;
    }

    /// <inheritdoc />
    public string ChangeKindPrefix { get; }

    /// <inheritdoc />
    public string StandingKindPrefix { get; }

    /// <inheritdoc />
    public IAdministrativeLevel Level => AdministrativeLevels.ByName(_level);
}

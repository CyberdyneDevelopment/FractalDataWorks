using Fdw.Collections;
using Fdw.Operations.Abstractions.Audit;

namespace Fdw.Services.Data;

/// <summary>One way past an item's owner that is recorded (FDW-7990).</summary>
public interface IDataStoreOwnerBypassType : ITypeOption<int, DataStoreOwnerBypassTypeBase>
{
    /// <summary>Gets what every change kind recorded for this way begins with; the action follows it.</summary>
    string ChangeKindPrefix { get; }

    /// <summary>Gets what every change kind recorded for standing given this way begins with; what gave it follows (FDW-8121).</summary>
    string StandingKindPrefix { get; }

    /// <summary>Gets the administrative level the record is filed at.</summary>
    IAdministrativeLevel Level { get; }
}

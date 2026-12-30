using Fdw.Collections;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>
/// Which group of test points a scenario's outcome counts toward (FDW-9685, from TechCom's TC-1560): passing, failing, not automated yet,
/// or no evidence. Each scenario outcome states its group, so a count never compares outcome names.
/// </summary>
public interface IPointGroup : ITypeOption<int, PointGroupBase>
{
    /// <summary>Gets its place when the groups are listed: passing first.</summary>
    int Order { get; }
}

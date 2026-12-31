using System.Collections.Generic;

namespace Fdw.ResultCodeReport;

/// <summary>One interface or abstract member of the set, and what the solution shows of its list (FDW-5777).</summary>
/// <param name="Member">The member, as the compiler writes it.</param>
/// <param name="Kind">"interface" or "abstract".</param>
/// <param name="Project">The project that declares it.</param>
/// <param name="List">The list it declares, as ResultCodeSet.ToString writes it (codes and ranges, ascending, joined by a comma; "no code" for an empty list); null when it declares none.</param>
/// <param name="Implementations">How many implementations or overrides the solution holds.</param>
/// <param name="NotInsideList">The implementations whose own list is not inside the member's, or that declare none, each named.</param>
/// <param name="WiderThanVisible">The member's list holds codes that no visible implementation returns: the contract says more than the code does.</param>
/// <param name="OutsideImplementerPossible">The member can be implemented or overridden outside the set: it is public or protected on a public type.</param>
/// <param name="MissingArgumentDeclaration">The member declares a list, at least one implementation or override the solution holds names a parameter in <c>[ReturnsCodesOfArgument]</c>, and the member does not name the parameter at that position itself (FDW-5783, FDW-5881): the gap the solver leaves.</param>
/// <param name="Reason">Why the member has no list, when it has none.</param>
public sealed record ReportRow(
    string Member,
    string Kind,
    string Project,
    string? List,
    int Implementations,
    IReadOnlyList<string> NotInsideList,
    bool WiderThanVisible,
    bool OutsideImplementerPossible,
    bool MissingArgumentDeclaration,
    string? Reason);

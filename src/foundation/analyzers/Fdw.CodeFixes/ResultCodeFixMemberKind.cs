namespace Fdw.CodeFixes;

/// <summary>What kind of method a run of the result-code fix worked on (FDW-5794).</summary>
public enum ResultCodeFixMemberKind
{
    /// <summary>A method with a body.</summary>
    Method,

    /// <summary>A member of an interface.</summary>
    Interface,

    /// <summary>An abstract or virtual member with no body.</summary>
    Abstract,

    /// <summary>A root with a body that can be overridden (virtual and not itself an override, an interface member with a default body): a contract, its bands the evidence of its body and of every override below it.</summary>
    Overridable,

    /// <summary>A class member an outside package can override that implements interface members with declared lists: it takes their bands (the bands common to all), which is what FDW065 already holds it to.</summary>
    InterfaceFollower,

    /// <summary>An override that an outside package can override again (non-sealed, in a non-sealed type, public or protected on a public type): it declares its root's bands, unchanged.</summary>
    OpenOverride,

    /// <summary>An override nobody outside can override (sealed, in a sealed type, or not reachable from outside): an implementation, with the exact list its body carries.</summary>
    ClosedOverride,
}

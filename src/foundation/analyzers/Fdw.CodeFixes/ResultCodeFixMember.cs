using System.Collections.Generic;

namespace Fdw.CodeFixes;

/// <summary>One method FDW066 reported and what a run of the result-code fix did with it (FDW-5794).</summary>
/// <remarks>Why a class: the project targets netstandard2.0, which has no init accessors for a record.</remarks>
public sealed class ResultCodeFixMember
{
    /// <summary>Initializes a new instance of the <see cref="ResultCodeFixMember"/> class.</summary>
    /// <param name="name">The member's display name.</param>
    /// <param name="kind">The kind of member.</param>
    /// <param name="project">The project the member is in.</param>
    /// <param name="filePath">The file the member is in.</param>
    /// <param name="list">The derived or proposed list, with no brackets; null when nothing was derived.</param>
    /// <param name="written">Whether the list was written.</param>
    /// <param name="implementations">How many implementations or overrides the solution holds; 0 for a method with a body.</param>
    /// <param name="outsideImplementerPossible">Whether code outside the solution can implement or override it.</param>
    /// <param name="blocker">Why it was not written.</param>
    /// <param name="detail">What blocked it, in words and names.</param>
    /// <param name="evidenceKnown">How many of the FDW members of a contract's chain (its own body and every implementation or override) have evidence.</param>
    /// <param name="evidenceTotal">How many FDW members the chain holds; 0 for a member that is not a contract root.</param>
    /// <param name="bandsSoFar">The bands the evidence known so far gives, with band 9; null for a member that is not a contract root.</param>
    /// <param name="sites">Where the returns the reading did not follow are, one line each: file, line, and what stopped it.</param>
    /// <param name="forwarders">The explicit interface implementations whose body calls this member: it is a hook behind an interface, not an implementation of one, and stays a root.</param>
    /// <param name="evidenceOutside">The failure messages of the member's own body whose codes are outside the bands it declares or takes, one line each: code, message, band, bands declared.</param>
    /// <param name="typeShape">What the member's containing type is: an interface, an abstract class, a class with virtual members, a sealed class.</param>
    public ResultCodeFixMember(
        string name,
        ResultCodeFixMemberKind kind,
        string project,
        string filePath,
        string? list,
        bool written,
        int implementations,
        bool outsideImplementerPossible,
        ResultCodeFixBlocker blocker,
        IReadOnlyList<string> detail,
        int evidenceKnown,
        int evidenceTotal,
        string? bandsSoFar,
        IReadOnlyList<string> sites,
        IReadOnlyList<string> forwarders,
        IReadOnlyList<string> evidenceOutside,
        string typeShape)
    {
        Name = name;
        Kind = kind;
        Project = project;
        FilePath = filePath;
        List = list;
        Written = written;
        Implementations = implementations;
        OutsideImplementerPossible = outsideImplementerPossible;
        Blocker = blocker;
        Detail = detail;
        EvidenceKnown = evidenceKnown;
        EvidenceTotal = evidenceTotal;
        BandsSoFar = bandsSoFar;
        Sites = sites;
        Forwarders = forwarders;
        EvidenceOutside = evidenceOutside;
        TypeShape = typeShape;
    }

    /// <summary>Gets the member's display name.</summary>
    public string Name { get; }

    /// <summary>Gets the kind of member.</summary>
    public ResultCodeFixMemberKind Kind { get; }

    /// <summary>Gets the project the member is in.</summary>
    public string Project { get; }

    /// <summary>Gets the file the member is in.</summary>
    public string FilePath { get; }

    /// <summary>Gets the derived list, or for a contract member that was only printed the list it would have; null when none was derived.</summary>
    public string? List { get; }

    /// <summary>Gets a value indicating whether the list was written.</summary>
    public bool Written { get; }

    /// <summary>Gets how many implementations or overrides the solution holds.</summary>
    public int Implementations { get; }

    /// <summary>Gets a value indicating whether code outside the solution can implement or override the member.</summary>
    public bool OutsideImplementerPossible { get; }

    /// <summary>Gets why the list was not written; <see cref="ResultCodeFixBlocker.None"/> when it was.</summary>
    public ResultCodeFixBlocker Blocker { get; }

    /// <summary>Gets what blocked it: the reasons the reading gave and the assemblies of the callees that declare nothing.</summary>
    public IReadOnlyList<string> Detail { get; }

    /// <summary>Gets how many FDW members of a contract's chain have evidence, so a domain that decides the contract sees what is known (k of <see cref="EvidenceTotal"/>).</summary>
    public int EvidenceKnown { get; }

    /// <summary>Gets how many FDW members the chain of a contract root holds: its own body and every implementation or override; 0 for any other member.</summary>
    public int EvidenceTotal { get; }

    /// <summary>Gets the bands the evidence known so far gives, with band 9, as a list; null for a member that is not a contract root. It is not a decision: members without evidence are not in it.</summary>
    public string? BandsSoFar { get; }

    /// <summary>Gets what the member's containing type is: "an interface", "an abstract class", "a class with virtual members" or "a sealed class". A domain deciding whether the type is a contract or should be sealed reads it.</summary>
    public string TypeShape { get; }

    /// <summary>Gets the explicit interface implementations whose body calls this member; empty for a member nothing forwards to.</summary>
    public IReadOnlyList<string> Forwarders { get; }

    /// <summary>Gets the failure messages of the member's own body whose codes lie outside the bands it declares or takes, one line each; empty when none does.</summary>
    public IReadOnlyList<string> EvidenceOutside { get; }

    /// <summary>Gets where the returns the reading did not follow are, one line each: file, line, and the call or value that stopped it.</summary>
    public IReadOnlyList<string> Sites { get; }
}

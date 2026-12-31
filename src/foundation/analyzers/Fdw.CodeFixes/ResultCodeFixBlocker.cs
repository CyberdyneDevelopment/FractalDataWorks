namespace Fdw.CodeFixes;

/// <summary>Why a run of the result-code fix left a method's list unwritten (FDW-5794).</summary>
public enum ResultCodeFixBlocker
{
    /// <summary>Nothing blocked it: the list was derived.</summary>
    None,

    /// <summary>A member with no body has no implementation the solution can see, or one of them is not derived.</summary>
    NoImplementationDerived,

    /// <summary>The member is a contract an outside implementer can implement, and the policy was to print it only.</summary>
    ContractMemberPrintedOnly,

    /// <summary>A method it calls declares no list and the run could not derive one; the callee's assembly is named in the detail.</summary>
    CalleeDeclaresNothing,

    /// <summary>An override that an outside package can override again declares its root's bands, and its root declares no list and none was derived (the root is named in the detail).</summary>
    RootHasNoList,

    /// <summary>A class member that implements interface members takes their bands, and one of those interface members declares no list and none was derived (named in the detail).</summary>
    InterfaceHasNoList,

    /// <summary>A class member implements interface members whose declared bands have nothing in common (the interface members are named in the detail).</summary>
    NoCommonBands,

    /// <summary>The list the member would be given falls outside the list of the member above it (the base member it overrides or an interface member it implements); the codes, that list and its member are named in the detail, and the finding is for the domain (FDW-5993).</summary>
    EvidenceOutsideRootList,

    /// <summary>The member returns a failed result built from a number below 20000 (a message's EventId or const ResultCode, or a named result code's number); no list is written for it, and the number and where it came from are named in the detail (FDW-6004).</summary>
    FailureNumberBelowFailureBands,

    /// <summary>A return of its own that the reading of a returned result cannot follow.</summary>
    ReturnCannotBeFollowed,

    /// <summary>The member calls one that names a parameter in <c>[ReturnsCodesOfArgument]</c>, and the argument it hands there cannot be followed: a delegate held in a variable, a field or a property, a parameter passed on, or a lambda whose return is not known (the argument and the reason are named in the detail; FDW-5881).</summary>
    ArgumentCannotBeFollowed,

    /// <summary>The member returns what a delegate returns, and the delegate is not one of its own parameters: a field, a property or a captured func. The codes are declared by hand where the delegate is accepted, and no analyzer checks what is handed there (FDW-5881).</summary>
    DelegateIsNotAParameter,
}

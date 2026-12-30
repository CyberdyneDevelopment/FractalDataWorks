namespace Fdw.CodeFixes;

/// <summary>
/// What a run of the result-code fix does with a member that has no body and that code outside the solution can implement (FDW-5794).
/// </summary>
/// <remarks>
/// Why a required choice: the list of such a member is a lower bound, the union of the implementations the solution can see, and an
/// outside implementer may return a code it does not hold. Whether that list is written is a decision about a contract, so the caller
/// states it; nothing here picks one.
/// </remarks>
public enum ContractMemberPolicy
{
    /// <summary>The list is derived from the implementations the solution holds and written as a proposal for review; its callers can then be written.</summary>
    Write,

    /// <summary>The list is only printed; the member counts as one the run cannot derive, so its callers stay unwritten.</summary>
    Print,
}

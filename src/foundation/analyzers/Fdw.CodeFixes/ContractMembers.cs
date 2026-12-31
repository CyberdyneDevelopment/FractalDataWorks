using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>Which members code outside a solution can implement or override (FDW-5794).</summary>
public static class ContractMembers
{
    /// <summary>Whether the member can be overridden or implemented at all: virtual, abstract, or an override that is not sealed, in a type that is not sealed.</summary>
    /// <param name="member">The method.</param>
    /// <returns><see langword="true"/> when a type can replace it, whether or not the member has a body.</returns>
    /// <remarks>Why the body does not matter: FDW065 bounds an override by the list of the member it replaces, so that list is a contract either way.</remarks>
    public static bool IsOverridable(IMethodSymbol member) =>
        (member.IsVirtual || member.IsAbstract || (member.IsOverride && !member.IsSealed)) && !member.ContainingType.IsSealed;

    /// <summary>Whether code the solution does not hold can implement or override the member.</summary>
    /// <param name="member">The interface or abstract member.</param>
    /// <returns><see langword="true"/> when the member and every type that holds it can be reached from outside.</returns>
    /// <remarks>Why public or protected on a public type: such a member can be implemented or overridden by another assembly.</remarks>
    public static bool CanBeImplementedOutside(IMethodSymbol member)
    {
        if (member.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
        {
            return false;
        }

        for (var type = member.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }
}

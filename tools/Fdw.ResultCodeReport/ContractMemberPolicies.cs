using System;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>The names of the contract-member policies on the command line.</summary>
internal static class ContractMemberPolicies
{
    private const string Write = "write";
    private const string Print = "print";

    /// <summary>The policy a name stands for.</summary>
    /// <param name="name">write or print.</param>
    /// <returns>The policy; null for any other name.</returns>
    public static ContractMemberPolicy? ByName(string name)
    {
        if (string.Equals(name, Write, StringComparison.Ordinal))
        {
            return ContractMemberPolicy.Write;
        }

        return string.Equals(name, Print, StringComparison.Ordinal) ? ContractMemberPolicy.Print : null;
    }

    /// <summary>The name of a policy on the command line.</summary>
    /// <param name="policy">The policy.</param>
    /// <returns>write or print.</returns>
    public static string NameOf(ContractMemberPolicy policy) => policy == ContractMemberPolicy.Write ? Write : Print;
}

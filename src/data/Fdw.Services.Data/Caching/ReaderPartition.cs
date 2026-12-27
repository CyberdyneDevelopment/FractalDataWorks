using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Data.Caching;

/// <summary>
/// What a caller may read, as part of the key a cached answer is kept under: its permissions, its roles and its organization, which <see cref="ContainerReads"/>
/// and <see cref="PrivilegedReads"/> judge a read by.
/// </summary>
/// <remarks>
/// The connection's own partition says whose session a read ran in. Two credentials of one person run in the same session and can still differ in what they may
/// read (a key that holds fewer permissions than its person), so without this a read refused to the one could be answered from the answer kept for the other.
/// </remarks>
public static class ReaderPartition
{
    private static readonly ConditionalWeakTable<IAuthenticationContext, string> Known = [];

    /// <summary>Gets the part of the key for a caller.</summary>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
    /// <returns>The same text for callers that may read the same; empty for no caller and for the system context, which is judged by neither rule.</returns>
    public static string Of(IAuthenticationContext? caller)
        => caller is null or { IsSystemContext: true } ? string.Empty : Known.GetValue(caller, Compute);

    private static string Compute(IAuthenticationContext caller)
    {
        var text = new StringBuilder();
        Append(text, "p", [.. caller.Permissions]);
        Append(text, "r", [.. caller.Roles]);
        text.Append("o:").Append(caller.ActiveOrgId?.ToString("N", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // Each value with its length, so no two lists make one text.
    private static void Append(StringBuilder text, string kind, string[] values)
    {
        foreach (var value in values.Where(value => value is not null).Select(value => value.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            text.Append(CultureInfo.InvariantCulture, $"{kind}{value.Length}:{value};");
    }
}

using System;
using System.Linq;

namespace Fdw.Data.Abstractions;

/// <summary>The key types a data set key may have, as a refusal lists them: read from the options that declare it (FDW-8042).</summary>
public static class AllowedDataSetKeyTypes
{
    /// <summary>The names of the <see cref="KeyTypes"/> options whose <c>AllowsDataSetKey</c> is true, in name order.</summary>
    /// <returns>The names, separated by commas.</returns>
    public static string Listed() =>
        string.Join(", ", KeyTypes.All().Where(type => type.AllowsDataSetKey).Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal));
}

using System;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>Reads the text a scenario writes a list in, "A, B, C", as the list of values it states.</summary>
internal static class ListText
{
    public static string[] Values(string text) =>
        text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

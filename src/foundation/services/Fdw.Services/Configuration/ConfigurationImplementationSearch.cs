using System.Collections.Generic;

namespace Fdw.Services.Configuration;

/// <summary>An implementation table a list search reaches, resolved from what the configuration declares (FDW-8168).</summary>
/// <param name="Container">The implementation table.</param>
/// <param name="KeyConditions">Each pair: a field of the domain table and the field of the implementation table that references it.</param>
/// <param name="Fields">The fields of the implementation table the text is looked for in.</param>
internal sealed record ConfigurationImplementationSearch(
    string Container, IReadOnlyList<(string LeftField, string RightField)> KeyConditions, IReadOnlyList<string> Fields);

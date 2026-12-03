using System.Collections.Generic;
using Fdw.Results;

namespace Fdw.Services.Tests.Steps;

internal sealed class UnattachedRowScenario
{
    public MemberPageStore? Store { get; set; }

    /// <summary>The answer of the read the scenario made, whatever form it took.</summary>
    public IGenericResult? Answer { get; set; }

    public List<string> Names { get; } = [];
}

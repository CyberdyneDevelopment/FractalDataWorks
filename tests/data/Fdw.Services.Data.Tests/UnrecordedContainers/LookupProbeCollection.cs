using Xunit;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>The tests that state the answer of the one lookup probe the connection types hold run one at a time.</summary>
[CollectionDefinition(nameof(LookupProbeCollection), DisableParallelization = true)]
public sealed class LookupProbeCollection
{
}

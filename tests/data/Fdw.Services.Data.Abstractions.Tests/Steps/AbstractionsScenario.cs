using Fdw.Results;
using Fdw.Services.Data.Abstractions.Messages;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>What one scenario holds between its steps. Reqnroll hands the same instance to every step class of a scenario.</summary>
internal sealed class AbstractionsScenario
{
    /// <summary>The failure the scenario builds, states as raised by a connection or wraps.</summary>
    public IGenericResult? Failure { get; set; }

    /// <summary>The message that was raised.</summary>
    public DataGatewayMessage? Message { get; set; }

    /// <summary>The discovery options that were stated.</summary>
    public DataStoreDiscoveryOptions? Options { get; set; }

    /// <summary>What a scan of the source files found: the offending files or lines, empty when the source is clean.</summary>
    public IReadOnlyList<string>? Offenders { get; set; }
}

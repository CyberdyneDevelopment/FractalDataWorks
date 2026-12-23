using System;
using System.Collections.Generic;
using System.Globalization;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>What one feature's scenarios did so far in this process.</summary>
internal sealed class DataTestMessagesFeature
{
    public string RunId { get; } = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

    // By pickle id, so that a test that is run again replaces its earlier result.
    public Dictionary<string, DataTestScenarioResult> Results { get; } = new(StringComparer.Ordinal);
}

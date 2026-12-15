using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Graphs.Tests.Steps;

/// <summary>What one scenario of GraphReadJoinTextCase.feature holds between its steps: each side's keys, the server's choice and the read's answer.</summary>
internal sealed class GraphReadJoinTextCaseScenario
{
    /// <summary>Gets or sets the keys of the orders.</summary>
    public IReadOnlyList<string> Orders { get; set; } = [];

    /// <summary>Gets or sets the keys of the refunds.</summary>
    public IReadOnlyList<string> Refunds { get; set; } = [];

    /// <summary>Gets or sets the policy that answers the server's choice.</summary>
    public IInMemoryJoinPolicy? Policy { get; set; }

    /// <summary>Gets or sets what the read answered.</summary>
    public IGenericResult<IReadOnlyList<IDictionary<string, object?>>>? Read { get; set; }
}

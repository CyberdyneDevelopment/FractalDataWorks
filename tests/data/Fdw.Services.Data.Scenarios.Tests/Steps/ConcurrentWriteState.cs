using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What the concurrent write scenarios (ConcurrentConfigurationWrites.feature, FDW-9487) were answered, so the Then steps judge every answer.</summary>
internal sealed class ConcurrentWriteState
{
    /// <summary>Every write the scenario sent, in the order its rounds ended.</summary>
    internal List<Written> Answers { get; } = [];

    /// <summary>The rounds of the same-name scenario: the two creates of one name each round sent.</summary>
    internal List<IReadOnlyList<Written>> SameNamePairs { get; } = [];

    /// <summary>The rounds of the update scenarios: the values each round's updates wrote, their answers, and what the read after them answered.</summary>
    internal List<UpdateRound> UpdateRounds { get; } = [];

    /// <summary>The rounds of the update-and-delete scenario: the delete each round sent and the read of the data set after both writes answered.</summary>
    internal List<DeleteRound> DeleteRounds { get; } = [];

    /// <summary>The kind changes the scenario sent, each with the read of its data set after its round's changes all answered.</summary>
    internal List<KindChange> KindChanges { get; } = [];

    /// <summary>One write and its answer: what kind of call it was, the name it was about, and the value it wrote when it was an update (a description or a display name).</summary>
    internal sealed record Written(string Call, string Name, string? Wrote, Answer Answer);

    /// <summary>One round of updates and the read made after all of them answered.</summary>
    internal sealed record UpdateRound(IReadOnlyList<Written> Updates, Answer Read);

    /// <summary>One change of a data set's kind and the read of the data set after it.</summary>
    internal sealed record KindChange(Written Change, Answer Read);

    /// <summary>One round of an update raced against a delete: the delete's answer and the read made after both answered.</summary>
    internal sealed record DeleteRound(Written Delete, Answer Read);
}

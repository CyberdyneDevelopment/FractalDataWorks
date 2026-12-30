using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>The run's end: the one sign that the run was not cut off.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestRunFinished")]
[ExcludeFromCodeCoverage]
public sealed class TestRunFinishedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestRunFinishedMessageKind"/> class.</summary>
    public TestRunFinishedMessageKind()
        : base("TestRunFinished", "testRunFinished")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        file.RunFinished = true;
    }
}

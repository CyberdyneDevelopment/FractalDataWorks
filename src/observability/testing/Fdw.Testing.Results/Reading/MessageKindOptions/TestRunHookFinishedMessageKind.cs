using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A run-level hook's result, kept with the id of its start.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestRunHookFinished")]
[ExcludeFromCodeCoverage]
public sealed class TestRunHookFinishedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestRunHookFinishedMessageKind"/> class.</summary>
    public TestRunHookFinishedMessageKind()
        : base("TestRunHookFinished", "testRunHookFinished")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "testRunHookStartedId") is { } started && JsonText.Child(message, "result", out var result))
        {
            file.RunHookResults.Add((started, result));
        }
    }
}

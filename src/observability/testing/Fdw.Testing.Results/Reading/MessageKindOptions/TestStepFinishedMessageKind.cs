using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A step's result, kept by its attempt's id and the step's id.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestStepFinished")]
[ExcludeFromCodeCoverage]
public sealed class TestStepFinishedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestStepFinishedMessageKind"/> class.</summary>
    public TestStepFinishedMessageKind()
        : base("TestStepFinished", "testStepFinished")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "testCaseStartedId") is { } attempt && JsonText.Of(message, "testStepId") is { } step
            && JsonText.Child(message, "testStepResult", out var result))
        {
            file.StepResults[(attempt, step)] = result;
        }
    }
}

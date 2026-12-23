using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>An attempt's end, kept by the attempt's id.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestCaseFinished")]
[ExcludeFromCodeCoverage]
public sealed class TestCaseFinishedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestCaseFinishedMessageKind"/> class.</summary>
    public TestCaseFinishedMessageKind()
        : base("TestCaseFinished", "testCaseFinished")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "testCaseStartedId") is { } attempt)
        {
            file.Finished[attempt] = message;
        }
    }
}

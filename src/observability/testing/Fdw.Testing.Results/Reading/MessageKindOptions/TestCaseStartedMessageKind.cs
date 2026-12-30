using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>An attempt of a test case, kept by the test case's id.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestCaseStarted")]
[ExcludeFromCodeCoverage]
public sealed class TestCaseStartedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestCaseStartedMessageKind"/> class.</summary>
    public TestCaseStartedMessageKind()
        : base("TestCaseStarted", "testCaseStarted")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "testCaseId") is { } testCase)
        {
            CucumberFile.Add(file.Attempts, testCase, message);
        }
    }
}

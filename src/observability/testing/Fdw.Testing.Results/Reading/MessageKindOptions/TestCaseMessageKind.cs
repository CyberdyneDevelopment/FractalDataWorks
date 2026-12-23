using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A scenario's test case, kept by its pickle's id.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestCase")]
[ExcludeFromCodeCoverage]
public sealed class TestCaseMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestCaseMessageKind"/> class.</summary>
    public TestCaseMessageKind()
        : base("TestCase", "testCase")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "pickleId") is { } pickle)
        {
            CucumberFile.Add(file.TestCases, pickle, message);
        }
    }
}

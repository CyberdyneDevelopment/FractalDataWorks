using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A run-level hook's start, kept by its id with the hook it ran.</summary>
[TypeOption(typeof(CucumberMessageKinds), "TestRunHookStarted")]
[ExcludeFromCodeCoverage]
public sealed class TestRunHookStartedMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TestRunHookStartedMessageKind"/> class.</summary>
    public TestRunHookStartedMessageKind()
        : base("TestRunHookStarted", "testRunHookStarted")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "id") is { } id && JsonText.Of(message, "hookId") is { } hook)
        {
            file.RunHookStarts[id] = hook;
        }
    }
}

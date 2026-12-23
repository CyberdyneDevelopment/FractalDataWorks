using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>A stack frame, by its class and method (<c>javaStackTraceElement</c>).</summary>
[TypeOption(typeof(HookSources), "JavaStackTraceElement")]
[ExcludeFromCodeCoverage]
public sealed class JavaStackTraceElementHookSource : HookSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="JavaStackTraceElementHookSource"/> class.</summary>
    public JavaStackTraceElementHookSource()
        : base("JavaStackTraceElement")
    {
    }

    /// <inheritdoc />
    public override string? Source(JsonElement reference)
        => JsonText.Child(reference, "javaStackTraceElement", out var frame) ? $"{JsonText.Of(frame, "className")}.{JsonText.Of(frame, "methodName")}" : null;
}

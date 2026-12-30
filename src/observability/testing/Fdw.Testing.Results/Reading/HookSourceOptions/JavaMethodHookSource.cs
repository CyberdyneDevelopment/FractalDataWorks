using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>A method, by its class and name (<c>javaMethod</c>): the form Reqnroll writes, a .NET method.</summary>
[TypeOption(typeof(HookSources), "JavaMethod")]
[ExcludeFromCodeCoverage]
public sealed class JavaMethodHookSource : HookSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="JavaMethodHookSource"/> class.</summary>
    public JavaMethodHookSource()
        : base("JavaMethod")
    {
    }

    /// <inheritdoc />
    public override string? Source(JsonElement reference)
        => JsonText.Child(reference, "javaMethod", out var method) ? $"{JsonText.Of(method, "className")}.{JsonText.Of(method, "methodName")}" : null;
}

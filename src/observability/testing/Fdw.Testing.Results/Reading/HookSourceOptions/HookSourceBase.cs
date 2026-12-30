using System.Text.Json;
using Fdw.Collections;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>Base for the forms a hook's source reference takes.</summary>
public abstract class HookSourceBase : TypeOptionBase<HookSourceBase>, IHookSource
{
    /// <summary>Initializes a new instance of the <see cref="HookSourceBase"/> class.</summary>
    /// <param name="name">The form's name in the collection.</param>
    protected HookSourceBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract string? Source(JsonElement reference);
}

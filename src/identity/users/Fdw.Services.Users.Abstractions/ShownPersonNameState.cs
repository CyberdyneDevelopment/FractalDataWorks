using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Users;

/// <summary>The name is in the answer.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PersonNameStates), "Shown")]
public sealed class ShownPersonNameState : PersonNameStateBase
{
    /// <summary>Initializes a new instance of the <see cref="ShownPersonNameState"/> class.</summary>
    public ShownPersonNameState()
        : base("Shown")
    {
    }
}

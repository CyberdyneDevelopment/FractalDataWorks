using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Users;

/// <summary>The caller may not read users, so no name is in the answer.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PersonNameStates), "NotPermitted")]
public sealed class NotPermittedPersonNameState : PersonNameStateBase
{
    /// <summary>Initializes a new instance of the <see cref="NotPermittedPersonNameState"/> class.</summary>
    public NotPermittedPersonNameState()
        : base("NotPermitted")
    {
    }
}

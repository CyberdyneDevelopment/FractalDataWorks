using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Users;

/// <summary>The users domain does not show this person to the caller, so no name is in the answer.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PersonNameStates), "NotVisible")]
public sealed class NotVisiblePersonNameState : PersonNameStateBase
{
    /// <summary>Initializes a new instance of the <see cref="NotVisiblePersonNameState"/> class.</summary>
    public NotVisiblePersonNameState()
        : base("NotVisible")
    {
    }
}

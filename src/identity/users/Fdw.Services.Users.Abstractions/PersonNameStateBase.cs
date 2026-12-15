using Fdw.Collections;

namespace Fdw.Services.Users;

/// <summary>Base class for what an answer says about a person's name (FDW-8022).</summary>
public abstract class PersonNameStateBase : TypeOptionBase<PersonNameStateBase>, IPersonNameState
{
    /// <summary>Initializes a new instance of the <see cref="PersonNameStateBase"/> class.</summary>
    /// <param name="name">The option name, the text an answer carries.</param>
    protected PersonNameStateBase(string name)
        : base(name)
    {
    }
}

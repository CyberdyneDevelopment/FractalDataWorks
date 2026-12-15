using Fdw.Collections;

namespace Fdw.Services.Users;

/// <summary>What an answer says about a person's name (FDW-8022).</summary>
public interface IPersonNameState : ITypeOption<int, PersonNameStateBase>
{
}

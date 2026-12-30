using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Users;

/// <summary>
/// What an answer that carries a person's id says about the person's name (FDW-8022): <c>Shown</c>, <c>NotPermitted</c> or <c>NotVisible</c>. A name is the users domain's to show, so an answer of another domain
/// states which of these it is, and never puts the id where the name belongs.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PersonNameStateBase), typeof(IPersonNameState), typeof(PersonNameStates))]
public abstract partial class PersonNameStates : TypeCollectionBase<PersonNameStateBase, IPersonNameState>
{
}

namespace Fdw.Services.Configuration;

/// <summary>
/// Declared by a domain provider whose list reads leave out a member nothing is attached under, and report it in the answer, instead of failing the whole list (FDW-8360).
/// </summary>
/// <remarks>
/// Why a declaration of the provider's type and not a setting with a default: whether one member of a kind a host no longer runs may stop every other member being read is a
/// property of the domain, as a domain's own text or read observer is (<see cref="IConfigurationOwnText{TRecord}"/>), and a domain that does not declare it keeps the
/// whole-list failure of FDW-3906. A read, update or delete of the one member is refused either way, and each member left out is carried on the answer with its refusal.
/// </remarks>
public interface IConfigurationListLeavesOutUnattached
{
}

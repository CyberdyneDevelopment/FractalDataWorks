using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>What the decision about one owner asks of the caller (FDW-8121): for a write of an owned item, or for giving standing in the owner.</summary>
/// <param name="IsMember">Whether the caller is a member of the owner in the sense the change asks for.</param>
/// <param name="HoldsOverride">Whether the caller holds the platform administrator's owner override.</param>
/// <param name="CrossTenant">Success when the caller's tenant may make the change in the owner's tenant.</param>
/// <param name="ByOwnersRule">Success when the owning workspace's own rule lets the caller make the change; its refusal when not.</param>
/// <param name="NonMemberWrite">What the setting in force for the owner's tenant does with a change by a non-member the rule admits.</param>
internal sealed record DataStoreOwnerFacts(
    Func<CancellationToken, Task<Result<bool>>> IsMember,
    Func<CancellationToken, Task<Result<bool>>> HoldsOverride,
    Func<CancellationToken, Task<Result>> CrossTenant,
    Func<CancellationToken, Task<Result>> ByOwnersRule,
    Func<CancellationToken, Task<Result<IDataStoreNonMemberWrite>>> NonMemberWrite);

using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>
/// What the decision of a write asks about the caller (FDW-8015). A write answers each question as it is asked; a read of many items answers
/// them from what it read in sets. The order they are asked in, and what each answer means, is the decision's alone.
/// </summary>
/// <param name="IsMember">Whether the caller owns the owning workspace or is a member of it who may write.</param>
/// <param name="HoldsOverride">Whether the caller holds the platform administrator's owner override.</param>
/// <param name="HoldsStoreWrite">Whether the caller holds the data store write permission.</param>
/// <param name="CrossTenant">Success when the caller's tenant may change the item's data store.</param>
/// <param name="ByOwnersRule">Success when the owning workspace's own rule lets the caller change it; its refusal when not.</param>
/// <param name="NonMemberWrite">
/// What the setting in force for the owner's tenant does with a write by a caller the owner's rule admits who is no member of the owner (FDW-7990).
/// </param>
internal sealed record DataStoreWriteFacts(
    Func<DataStoreItemOwner, CancellationToken, Task<IGenericResult<bool>>> IsMember,
    Func<CancellationToken, Task<IGenericResult<bool>>> HoldsOverride,
    Func<CancellationToken, Task<IGenericResult<bool>>> HoldsStoreWrite,
    Func<CancellationToken, Task<IGenericResult>> CrossTenant,
    Func<DataStoreItemOwner, CancellationToken, Task<IGenericResult>> ByOwnersRule,
    Func<CancellationToken, Task<IGenericResult<IDataStoreNonMemberWrite>>> NonMemberWrite);

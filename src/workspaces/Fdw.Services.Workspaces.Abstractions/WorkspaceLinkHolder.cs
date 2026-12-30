using System;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>
/// States that a kind's things are held inside the things of another kind, and what the held thing is, so a workspace link of a held thing is found and retired when its
/// holder is deleted or changed (FDW-8740).
/// </summary>
/// <param name="KindName">The name of the kind whose things hold this kind's: a data path is held by a data store.</param>
/// <param name="HeldType">The configuration type of the held thing, whose durable <c>Id</c> the workspace link of the thing carries.</param>
/// <remarks>
/// A kind with no holder is a member of its own domain: the provider of that domain unplaces it when it is deleted. A kind with a holder is not: no provider deletes
/// it by itself, and the provider of its holder hears that it was removed through <c>IConfigurationChildRemovalObserver</c>.
/// </remarks>
public sealed record WorkspaceLinkHolder(string KindName, Type HeldType);

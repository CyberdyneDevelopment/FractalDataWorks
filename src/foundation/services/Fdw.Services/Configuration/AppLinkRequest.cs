using System;

namespace Fdw.Services.Configuration;

/// <summary>A member of a domain that is put in an app or taken out of one (FDW-10000).</summary>
/// <param name="Kind">What the member is, as its provider states it (<see cref="IAppLinkedConfigurationProvider{TImplementationConfiguration}.AppLinkKind"/>).</param>
/// <param name="Id">The member's durable id.</param>
/// <param name="Name">The member's name, for the messages.</param>
public sealed record AppLinkRequest(string Kind, Guid Id, string Name);

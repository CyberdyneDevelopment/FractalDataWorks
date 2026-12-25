using System;
using Fdw.Services.Configuration;

namespace Fdw.Services.Organizations;

/// <summary>Where the organizations are stored. The host's multitenancy option registers it, because the option knows; <see cref="OrganizationTypes"/> refuses to start a host without one.</summary>
/// <param name="Place">Says where the organizations are, asked the first time a row is read.</param>
public sealed record OrganizationStore(Func<ConfigurationPlace> Place);

using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>An accessor that holds the context it is given, as the host's does for one call flow.</summary>
internal sealed class TestAccessor : IAuthenticationContextAccessor
{
    /// <inheritdoc/>
    public IAuthenticationContext? Current { get; set; }
}

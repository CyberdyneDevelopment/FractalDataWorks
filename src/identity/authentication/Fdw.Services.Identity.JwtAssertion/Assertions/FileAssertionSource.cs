using System;
using System.IO;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Identity.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.JwtAssertion.Assertions;

/// <summary>
/// Reads a federated assertion from a file — the shape a projected service-account token takes, where
/// the platform writes the assertion to a path and refreshes it in place.
/// </summary>
/// <remarks>
/// The file is read on every acquisition rather than cached here, because the platform rewrites it as
/// the assertion rotates. Caching the file contents would pin the first assertion and start failing
/// once it expired; the token cache upstream is what keeps this from being a per-request read.
/// </remarks>
[TypeOption(typeof(FederatedAssertionSources), "File")]
public sealed class FileAssertionSource : FederatedAssertionSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="FileAssertionSource"/> class.</summary>
    public FileAssertionSource() : base("File")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(61003, 71002)]
    public override Result<string> Read(string configurationName, string location, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(location) || !File.Exists(location))
            return Failure.From(IdentityLog<FileAssertionSource>.AssertionNotAvailable(logger.ForOwner<FileAssertionSource>(), configurationName, Name, location));

        try
        {
            return File.ReadAllText(location).Trim() is { Length: > 0 } assertion
                ? Result<string>.Succeeded(assertion)
                : Failure.From(IdentityLog<FileAssertionSource>.AssertionNotAvailable(logger.ForOwner<FileAssertionSource>(), configurationName, Name, location));
        }
        catch (IOException ex)
        {
            return Failure.From(IdentityLog<FileAssertionSource>.AssertionUnreadable(logger.ForOwner<FileAssertionSource>(), ex, configurationName, Name, location));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failure.From(IdentityLog<FileAssertionSource>.AssertionUnreadable(logger.ForOwner<FileAssertionSource>(), ex, configurationName, Name, location));
        }
    }
}

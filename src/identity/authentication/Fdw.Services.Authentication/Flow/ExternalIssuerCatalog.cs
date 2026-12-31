using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// Reads the issuers this deployment can resolve from the steps that federate.
/// </summary>
/// <remarks>
/// The step collection IS the registry: an option that federates says which authority it hands the
/// caller to, so the set is whatever this deployment has actually configured rather than a second
/// list somebody maintains beside it.
/// </remarks>
public sealed class ExternalIssuerCatalog : IExternalIssuerCatalog
{
    private readonly Func<IEnumerable<(string Name, IFederatingAuthenticationStep Step)>> _federating;
    private readonly ILogger<ExternalIssuerCatalog> _logger;

    /// <summary>Initializes a new instance of the <see cref="ExternalIssuerCatalog"/> class.</summary>
    /// <param name="logger">Records an authority that cannot state its issuer.</param>
    public ExternalIssuerCatalog(ILogger<ExternalIssuerCatalog>? logger = null)
        : this(() => AuthenticationStepTypes.All().Values
            .Where(option => option is IFederatingAuthenticationStep)
            .Select(option => (option.Name, (IFederatingAuthenticationStep)option)), logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExternalIssuerCatalog"/> class over the given federating steps.</summary>
    /// <param name="federating">The federating steps, each with the name it is registered by, read on every call.</param>
    /// <param name="logger">Records an authority that cannot state its issuer.</param>
    internal ExternalIssuerCatalog(
        Func<IEnumerable<(string Name, IFederatingAuthenticationStep Step)>> federating, ILogger<ExternalIssuerCatalog>? logger = null)
    {
        _federating = federating;
        _logger = logger ?? NullLogger<ExternalIssuerCatalog>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Each federating step states every issuer it can prove, so a step that sends different flows to
    /// different authorities contributes each of them.
    /// An authority that cannot state its issuer is logged and leaves the set incomplete. Failing
    /// the whole read instead would let one misconfigured authority block bindings for every other
    /// one — and an unreadable authority cannot make a readable issuer untrue. The incompleteness
    /// travels with the set so that a caller about to REFUSE something knows it cannot.
    /// </remarks>
    [ReturnsResultCodes]
    public async Task<Result<ExternalIssuerSet>> Read(CancellationToken cancellationToken = default)
    {
        var issuers = new List<string>();
        var complete = true;

        foreach (var (name, federating) in _federating())
        {
            var read = await federating.GetIssuers(cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
            {
                // The caller is told by the set, which is not complete.
                read.LogAndEnd(reason => ExternalIssuerCatalogLog<ExternalIssuerCatalog>.IssuerUnreadable(_logger, name, reason.Message));
                complete = false;
                continue;
            }

            if (readValue is not { Count: > 0 } stated)
            {
                ExternalIssuerCatalogLog<ExternalIssuerCatalog>.IssuerUnreadable(_logger, name, "no issuer returned");
                complete = false;
                continue;
            }

            foreach (var issuer in stated)
            {
                if (string.IsNullOrWhiteSpace(issuer))
                {
                    ExternalIssuerCatalogLog<ExternalIssuerCatalog>.IssuerUnreadable(_logger, name, "an empty issuer returned");
                    complete = false;
                }
                else if (!issuers.Contains(issuer, StringComparer.Ordinal))
                {
                    issuers.Add(issuer);
                }
            }
        }

        return Result<ExternalIssuerSet>.Succeeded(new ExternalIssuerSet(issuers, complete));
    }
}

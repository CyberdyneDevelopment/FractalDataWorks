using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Connections.Http.Abstractions;
using Fdw.Services.Connections.Http.Protocols;

namespace Fdw.Services.Connections.Http.Security;

/// <summary>
/// Base class for SOAP security processor implementations.
/// </summary>
[ExcludeFromCodeCoverage] // Excluded: requires HTTP connections
public abstract class SoapSecurityProcessorBase : TypeOptionBase<SoapSecurityProcessorBase>, ISoapSecurityProcessor
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoapSecurityProcessorBase"/> class.
    /// </summary>
    /// <param name="name">The processor name.</param>
    /// <param name="description">The processor description.</param>
    protected SoapSecurityProcessorBase(string name, string description)
        : base(name)
    {
        Description = description;
    }

    /// <inheritdoc/>
    public new string Description { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Task<Result<XDocument>> Process(
        XDocument envelope,
        SoapVersion soapVersion,
        HttpProtocolContext context,
        CancellationToken cancellationToken);
}

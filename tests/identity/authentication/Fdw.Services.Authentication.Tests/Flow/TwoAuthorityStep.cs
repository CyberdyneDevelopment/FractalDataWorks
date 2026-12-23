using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// A federating step that relays one of two authorities on different issuers, by the <c>Authority</c>
/// its settings name: <c>corp</c> proves <c>mfa</c>, <c>partner</c> proves <c>otp</c>. The reads that
/// take no settings fail, as a step must when its authorities disagree.
/// </summary>
internal sealed class TwoAuthorityStep : IConfiguredFederatingAuthenticationStep, IConfiguredAuthorityAssertingAuthenticationStep
{
    public const string CorpIssuer = "https://corp.example/";
    public const string PartnerIssuer = "https://partner.example/";

    private static readonly Dictionary<string, (string Name, string Issuer, string[] Methods)> Authorities = new(StringComparer.Ordinal)
    {
        ["corp"] = ("Corp sign-in", CorpIssuer, ["mfa"]),
        ["partner"] = ("Partner sign-in", PartnerIssuer, ["otp"]),
    };

    public string Name => "TwoAuthorities";

    public IReadOnlyList<IContextElement> Requires => [];

    public IReadOnlyList<IContextElement> Contributes => [ContextElements.Subject];

    public IReadOnlyList<string> AuthenticationMethods => [];

    /// <summary>The settings a step row gives this step to name an authority.</summary>
    public static string Settings(string authority) => JsonSerializer.Serialize(new { Authority = authority });

    public Task<IGenericResult<string>> GetAuthorityName(CancellationToken cancellationToken = default) => Task.FromResult(Ambiguous<string>());

    public Task<IGenericResult<string>> GetIssuer(CancellationToken cancellationToken = default) => Task.FromResult(Ambiguous<string>());

    public Task<IGenericResult<IReadOnlyList<string>>> ProvableMethods(CancellationToken cancellationToken = default)
        => Task.FromResult(Ambiguous<IReadOnlyList<string>>());

    public Task<IGenericResult<string>> GetAuthorityName(string? configuration, CancellationToken cancellationToken = default)
        => Task.FromResult(Named(configuration) is { } a ? GenericResult<string>.Success(a.Name) : Unnamed<string>());

    public Task<IGenericResult<string>> GetIssuer(string? configuration, CancellationToken cancellationToken = default)
        => Task.FromResult(Named(configuration) is { } a ? GenericResult<string>.Success(a.Issuer) : Unnamed<string>());

    public Task<IGenericResult<IReadOnlyList<string>>> GetIssuers(CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IReadOnlyList<string>>.Success([.. Authorities.Values.Select(a => a.Issuer)]));

    public Task<IGenericResult<IReadOnlyList<string>>> ProvableMethods(string? configuration, CancellationToken cancellationToken = default)
        => Task.FromResult(Named(configuration) is { } a ? GenericResult<IReadOnlyList<string>>.Success(a.Methods) : Unnamed<IReadOnlyList<string>>());

    public Task<IGenericResult<StepOutcome>> Execute(AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    private static (string Name, string Issuer, string[] Methods)? Named(string? configuration)
        => configuration is not null
            && JsonDocument.Parse(configuration).RootElement.TryGetProperty("Authority", out var authority)
            && authority.GetString() is { } name
            && Authorities.TryGetValue(name, out var found)
            ? found
            : null;

    private static IGenericResult<T> Ambiguous<T>() => GenericResult<T>.Failure(new GenericMessage("The authorities disagree on the issuer."));

    private static IGenericResult<T> Unnamed<T>() => GenericResult<T>.Failure(new GenericMessage("The settings name no declared authority."));
}

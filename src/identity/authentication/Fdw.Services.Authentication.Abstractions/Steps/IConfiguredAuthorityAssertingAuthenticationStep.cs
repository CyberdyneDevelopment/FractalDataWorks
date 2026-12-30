using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// An authority-asserting step whose authority is named by the settings each flow gives it.
/// </summary>
/// <remarks>
/// Sign-in admission and flow administration read a flow's step rows, so they hold the settings that
/// name the authority. A step that can relay several authorities answers
/// <see cref="ProvableMethods(string?, CancellationToken)"/> from the one those settings name.
/// <see cref="AuthorityAssertingAuthenticationStepExtensions"/> answers the same read for any
/// authority-asserting step, through this member when the step implements it and through
/// <see cref="IAuthorityAssertingAuthenticationStep.ProvableMethods(CancellationToken)"/> otherwise.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfiguredAuthorityAssertingAuthenticationStep : IAuthorityAssertingAuthenticationStep
{
    /// <summary>Reads the authority the step's settings for one flow name and returns the methods it permits this step to assert.</summary>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The methods the authority permits, empty when it permits none, or a failure with its own coded message when the settings or the authority cannot be read.</returns>
    Task<Result<IReadOnlyList<string>>> ProvableMethods(string? configuration, CancellationToken cancellationToken = default);
}

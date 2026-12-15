using Fdw.Collections;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>
/// One option of <see cref="HostedToolStatuses"/>: where a call of a tool the provider runs itself stands.
/// </summary>
public interface IHostedToolStatus : ITypeOption<int, HostedToolStatusBase>
{
    /// <summary>Gets a value indicating whether the call has ended, so no later activity of it follows.</summary>
    bool HasEnded { get; }

    /// <summary>Gets a value indicating whether the call ended with what it was asked for, so its result can be counted and kept.</summary>
    bool Succeeded { get; }
}

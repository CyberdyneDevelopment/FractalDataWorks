using System.Collections.Generic;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What the scoped reporters of HostScopedBufferedWriter.feature wrote (FDW-9639): each start's step, and each reporter that was disposed.</summary>
internal sealed class ScopedStarts
{
    /// <summary>Gets each start in the order it was written, with the reporter that wrote it.</summary>
    public List<(string Step, ScopedStartReporter Reporter)> Written { get; } = [];

    /// <summary>Gets the authentication context each start was written under, in the order written.</summary>
    public List<IAuthenticationContext?> WrittenAs { get; } = [];

    /// <summary>Gets each reporter whose scope was disposed.</summary>
    public List<ScopedStartReporter> Disposed { get; } = [];
}

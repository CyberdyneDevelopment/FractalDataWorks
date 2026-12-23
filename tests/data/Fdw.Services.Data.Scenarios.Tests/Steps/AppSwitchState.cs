using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The switches a scenario asked for (FDW-10296), so the hook puts each app back.</summary>
internal sealed class AppSwitchState
{
    /// <summary>Each app asked for, with who has it. The tenant sorts first: an organization takes an app back only while its tenant has it.</summary>
    internal SortedSet<(AppHolder Holder, string App)> Asked { get; } = [];
}

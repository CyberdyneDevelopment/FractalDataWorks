using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Abstractions;

/// <summary>
/// The client contract of a SignalR hub, whose method signatures carry no CancellationToken.
/// </summary>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class HubClientContractAttribute : Attribute
{
}

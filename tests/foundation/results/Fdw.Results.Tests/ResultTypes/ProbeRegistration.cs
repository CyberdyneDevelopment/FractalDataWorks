using System.Runtime.CompilerServices;

namespace Fdw.Results.Tests;

internal static class ProbeRegistration
{
    [ModuleInitializer]
    internal static void Register() => ResultTypes.RegisterMember(new ProbeResultType());
}

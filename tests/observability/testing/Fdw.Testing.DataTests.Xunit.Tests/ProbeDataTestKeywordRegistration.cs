using System.Runtime.CompilerServices;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests.Xunit.Tests;

/// <summary>A keyword a test project declares registers itself when the project's module loads, which the step check does first.</summary>
internal static class ProbeDataTestKeywordRegistration
{
    [ModuleInitializer]
    internal static void Register() => DataTestKeywords.RegisterMember(new ProbeDataTestKeyword());
}

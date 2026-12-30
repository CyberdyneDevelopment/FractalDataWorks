using System.Runtime.CompilerServices;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;

namespace Fdw.Testing.DataTests.Abstractions.Tests;

/// <summary>
/// Registers this assembly's own keyword: the registration generator registers options found in referenced assemblies, never a project's own
/// (FDW-3541). A module initializer runs before any test reads, and so closes, the collection.
/// </summary>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Register() => DataTestKeywords.RegisterMember(new VerifyDataTestKeyword());
}

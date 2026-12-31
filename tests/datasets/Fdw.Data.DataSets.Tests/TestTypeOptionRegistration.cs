using System.Runtime.CompilerServices;
using Fdw.Data.Abstractions;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// Registers the transformation this test assembly declares: the generated module initializer of an executable registers the options of the assemblies it references,
/// and never its own.
/// </summary>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Initialize() => TransformationTypes.RegisterMember(new CancelledFieldTransformer());
}

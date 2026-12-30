using System.Runtime.CompilerServices;
using Fdw.Data.RowSources;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>Registers <see cref="NothingWrittenFormat"/>, once per test process.</summary>
/// <remarks>A type collection freezes when it is first read; a module initializer runs before any other code of the assembly.</remarks>
internal static class NothingWrittenFormatRegistration
{
    [ModuleInitializer]
    internal static void Register() => RecordWriterTypes.RegisterMember(new NothingWrittenFormat());
}

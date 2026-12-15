using System.Runtime.CompilerServices;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Tests.Scenarios;

namespace Fdw.Documents.Records.Tests;

/// <summary>
/// Registers this assembly's own type options: the registration generator registers options found in referenced assemblies, never a project's own
/// (FDW-3541). It is the one place they are registered (FDW-8208).
/// </summary>
/// <remarks>
/// DocumentLinkTargets.feature (FDW-8979) links to the kinds Gadget and Widget, which only these scenarios declare. The cited source answers for every kind in
/// <see cref="DocumentLinkTargetKinds"/>; without this registration the collection holds none of them, and the store answers as if only the connection's kinds exist.
/// A module initializer runs before any other code of the assembly, so the kinds are registered before any test or scenario reads, and freezes, the collection.
/// </remarks>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Register()
    {
        DocumentLinkTargetKinds.RegisterMember(new GadgetLinkTargetKind());
        DocumentLinkTargetKinds.RegisterMember(new WidgetLinkTargetKind());
    }
}

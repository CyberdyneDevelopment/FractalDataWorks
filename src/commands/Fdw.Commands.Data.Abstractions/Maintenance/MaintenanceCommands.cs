using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The maintenance commands (FDW-10372). They are a family of their own, apart from <c>DataCommands</c>, because every connection
/// answers every data command and only a database that can do the work answers these.
/// </summary>
[TypeCollection(typeof(MaintenanceCommandBase), typeof(IMaintenanceCommand), typeof(MaintenanceCommands))]
[ExcludeFromCodeCoverage]
public abstract partial class MaintenanceCommands : TypeCollectionBase<MaintenanceCommandBase, IMaintenanceCommand>
{
}

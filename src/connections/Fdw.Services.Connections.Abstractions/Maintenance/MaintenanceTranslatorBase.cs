using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>Base class for the maintenance translators of a database (FDW-10372).</summary>
public abstract class MaintenanceTranslatorBase : TypeOptionBase<MaintenanceTranslatorBase>, IMaintenanceTranslator
{
    /// <summary>Initializes a new instance of the <see cref="MaintenanceTranslatorBase"/> class.</summary>
    /// <param name="name">The command's name in <see cref="MaintenanceCommands"/>.</param>
    protected MaintenanceTranslatorBase(string name) : base(name)
    {
    }

    /// <inheritdoc />
    public abstract MaintenancePlan? Plan(IMaintenanceCommand command);
}

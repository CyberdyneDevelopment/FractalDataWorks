using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// One database's translation of one maintenance command (FDW-10372). Its name is the command's name in <see cref="MaintenanceCommands"/>.
/// </summary>
public interface IMaintenanceTranslator : ITypeOption<int, IMaintenanceTranslator>
{
    /// <summary>Translates a command.</summary>
    /// <param name="command">The maintenance command.</param>
    /// <returns>The plan, or null when the command is not the one this translator is for.</returns>
    MaintenancePlan? Plan(IMaintenanceCommand command);
}

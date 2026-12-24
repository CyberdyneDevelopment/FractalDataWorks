using System;
using System.Collections.Generic;
using Fdw.ServiceTypes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>The base of FDW's maintenance steps (FDW-10373): each works on a data store, takes an optional timeout and moves no rows.</summary>
/// <remarks>
/// The tuning values (the timeout, a purge's batch size) are declared here and by each type. A host changes one with
/// <c>ServiceTypeDefaults.Override(ComponentTypes.ByName("PurgeRows"), "TimeoutSeconds", 60)</c> in a Configure body, and a value the step has wins over both.
/// </remarks>
public abstract class MaintenanceComponentTypeBase : ComponentTypeBase, IMaintenanceComponentType, IDeclaresDefaults
{
    /// <summary>The default for a step without a timeout: how long each statement may run, in seconds.</summary>
    public const string TimeoutSecondsDefault = "TimeoutSeconds";

    /// <summary>The setting that makes a step work on every table.</summary>
    protected static readonly StageMember AllTables = new(
        "allTables", "Boolean", false, "Whether it works on every table of the database. State this as true or list the tables, not both.");

    /// <summary>The setting that lists the tables a step works on.</summary>
    protected static readonly StageMember Tables = new(
        "tables", "Text", false, "The tables it works on, one on each line as schema.table. State these or allTables, not both.", SummarisesComponent: true);

    /// <summary>Initializes a new instance of the <see cref="MaintenanceComponentTypeBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="displayName">The label.</param>
    /// <param name="description">What the step does.</param>
    /// <param name="timeoutSeconds">The default timeout of each statement, in seconds.</param>
    /// <param name="settings">The step's settings besides its data store and its timeout.</param>
    /// <param name="defaults">The step's other tuning defaults.</param>
    protected MaintenanceComponentTypeBase(
        string name, string displayName, string description, int timeoutSeconds, IReadOnlyList<StageMember> settings, params (string Field, object Value)[] defaults)
        : base(
            name,
            displayName,
            description,
            "Maintenance",
            holdsComponents: false,
            [
                new StageMember("dataStore", "Text", true, "The data store it works on. It may be one the host itself runs on."),
                .. settings,
                new StageMember("timeoutSeconds", "Number", false, "How long each statement may run, in seconds; absent, the default of this kind of step applies."),
            ])
    {
        DeclaredDefaults = ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal) { [TimeoutSecondsDefault] = timeoutSeconds }, defaults);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, object> DeclaredDefaults { get; }
}

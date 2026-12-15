namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The HCL-LCL settings a host states (FDW-9501), read once when the type registers: the default is declared on <see cref="HclLclEvaluationType"/>, and a host changes it
/// with <c>ServiceTypeDefaults.Override</c> or in its configuration.
/// </summary>
public sealed class HclLclSettings
{
    /// <summary>Initializes a new instance of the <see cref="HclLclSettings"/> class.</summary>
    /// <param name="samplesKeptPerSubject">How many samples of a fact are kept on a subject for each evaluation.</param>
    public HclLclSettings(int samplesKeptPerSubject)
    {
        SamplesKeptPerSubject = samplesKeptPerSubject;
    }

    /// <summary>Gets how many samples of a fact are kept on a subject for each evaluation; older ones are removed when a new one is kept.</summary>
    public int SamplesKeptPerSubject { get; }
}

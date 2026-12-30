namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Given a parameter "&lt;parameter&gt;" is "&lt;value&gt;": a value the scenario's steps read by name.</summary>
public sealed class DataTestParameterStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestParameterStep"/> class.</summary>
    /// <param name="parameter">The parameter's name.</param>
    /// <param name="value">The parameter's value.</param>
    public DataTestParameterStep(string parameter, string value)
    {
        Parameter = parameter;
        Value = value;
    }

    /// <summary>Gets the parameter's name.</summary>
    public string Parameter { get; }

    /// <summary>Gets the parameter's value.</summary>
    public string Value { get; }
}

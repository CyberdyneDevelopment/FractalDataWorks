using System.Collections.Generic;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The values a phrase read for its parameters, each of the type its data type reads, keyed by parameter name.</summary>
public sealed class DataTestArguments
{
    private readonly IReadOnlyDictionary<string, object> _values;

    /// <summary>Initializes a new instance of the <see cref="DataTestArguments"/> class.</summary>
    /// <param name="values">The values, keyed by parameter name.</param>
    public DataTestArguments(IReadOnlyDictionary<string, object> values)
    {
        _values = values;
    }

    /// <summary>Whether the step stated <paramref name="parameter"/>; a required one always is.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> when it has a value.</returns>
    public bool States(IDataTestParameter parameter) => _values.ContainsKey(parameter.Name);

    /// <summary>Gets the value read for <paramref name="parameter"/>, as the type its data type reads.</summary>
    /// <typeparam name="T">The type the parameter's data type reads.</typeparam>
    /// <param name="parameter">A parameter the step stated.</param>
    /// <returns>The value.</returns>
    public T Value<T>(IDataTestParameter parameter) => (T)_values[parameter.Name];
}

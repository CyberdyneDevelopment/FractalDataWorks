namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Expect "&lt;dataSet&gt;" to pass the rule "&lt;rule&gt;": the data set passes the quality rule.</summary>
public sealed class DataTestQualityRuleStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestQualityRuleStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="rule">The quality rule's name.</param>
    public DataTestQualityRuleStep(string dataSet, string rule)
    {
        DataSet = dataSet;
        Rule = rule;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }

    /// <summary>Gets the quality rule's name.</summary>
    public string Rule { get; }
}

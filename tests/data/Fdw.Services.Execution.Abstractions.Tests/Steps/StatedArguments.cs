namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>
/// An Examples cell cannot hold null, so a row says an argument is not given with the words "no value". The step then calls the constructor that
/// takes only the arguments that are given, which is the call the old test made for that row.
/// </summary>
internal static class StatedArguments
{
    public const string NoValue = "no value";

    public static bool IsGiven(string argument) => !string.Equals(argument, NoValue, StringComparison.Ordinal);

    /// <summary>A row that gives arguments in a combination no constructor takes; none of the old tests made such a call.</summary>
    public static NotSupportedException NoConstructorTakes() =>
        new("No constructor takes the arguments this row gives.");
}

namespace Fdw.CodeFixes;

/// <summary>
/// One expression the fix replaces with a dispatch through ResultTypes, and what the dispatch is written from (FDW-5478).
/// </summary>
internal sealed class DispatchEdit
{
    public DispatchEdit(string received, string resultArgument, bool keepsMessage, bool receivedHasValue)
    {
        Received = received;
        ResultArgument = resultArgument;
        KeepsMessage = keepsMessage;
        ReceivedHasValue = receivedHasValue;
    }

    /// <summary>Gets the name of the received result the dispatch is handed.</summary>
    public string Received { get; }

    /// <summary>Gets the type argument of the result the method returns.</summary>
    public string ResultArgument { get; }

    /// <summary>Gets a value indicating whether the replaced expression is <c>Failure(message)</c>, whose message becomes the context message.</summary>
    public bool KeepsMessage { get; }

    /// <summary>Gets a value indicating whether the received result is a <c>Result&lt;T&gt;</c>, which Process is handed as <c>WithoutValue()</c> (FDW-8863).</summary>
    public bool ReceivedHasValue { get; }
}

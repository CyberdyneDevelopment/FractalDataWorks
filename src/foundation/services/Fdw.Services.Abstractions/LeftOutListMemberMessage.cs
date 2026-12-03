using Fdw.Messages;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The message a successful list read carries for each member it answered without (FDW-8360), so the members left out travel with the members read.
/// </summary>
/// <remarks>
/// Why a message of its own type: a list's result, the endpoint that answers it, the client that reads that answer and a background pass each pass it on, and each
/// reads which member it is from <see cref="Member"/> rather than from the message's text. Its code and text are the refusal's.
/// </remarks>
public class LeftOutListMemberMessage : GenericMessage
{
    /// <summary>Initializes a new instance of the <see cref="LeftOutListMemberMessage"/> class.</summary>
    /// <param name="member">The member the list answered without.</param>
    public LeftOutListMemberMessage(LeftOutListMember member)
        : base(MessageSeverity.Warning, member.Message, member.Code)
    {
        Member = member;
    }

    /// <summary>Gets the member the list answered without.</summary>
    public LeftOutListMember Member { get; }
}

using Fdw.Messages;
using Fdw.Results;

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

    /// <summary>Makes the message of a member from its refusal.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="implementation">The implementation the member's row states.</param>
    /// <param name="refusal">The failure or the cancel that left the member out.</param>
    /// <returns>The message, with the refusal's last code and text.</returns>
    [ReturnsCodesOfArgument(nameof(refusal))]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static LeftOutListMemberMessage Of(string name, string implementation, Result refusal) =>
        new(new LeftOutListMember
        {
            Name = name,
            Implementation = implementation,
            Code = refusal.Messages[refusal.Messages.Count - 1].Code,
            Message = refusal.Messages[refusal.Messages.Count - 1].Message,
        });

    /// <summary>Gets the member the list answered without.</summary>
    public LeftOutListMember Member { get; }
}

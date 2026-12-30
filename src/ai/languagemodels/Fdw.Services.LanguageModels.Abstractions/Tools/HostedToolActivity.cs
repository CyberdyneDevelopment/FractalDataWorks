
namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>
/// What a tool the provider runs itself did, and what it found: the call it belongs to, where the call stands, and, for a tool that makes an image, the image.
/// </summary>
/// <remarks>
/// A provider reports one call in several activities as it runs; the call id ties them together, so a consumer counts a call once and keeps the result of
/// the activity whose status ended with success.
/// </remarks>
public sealed class HostedToolActivity
{
    /// <summary>Initializes a new instance of the <see cref="HostedToolActivity"/> class, for a producer that states no call id, status or image.</summary>
    /// <param name="kind">The kind of hosted tool.</param>
    /// <param name="description">What the tool did, for example the query it ran.</param>
    /// <param name="result">What it found, or <see langword="null"/> while it is still running.</param>
    /// <remarks>
    /// This form's own contract says a result of <see langword="null"/> means the tool is still running, so its status is <c>InProgress</c> without a result
    /// and <c>Completed</c> with one. It cannot state a failed call, a call id or an image: a producer that knows them uses the other constructor.
    /// </remarks>
    public HostedToolActivity(IHostedToolKind kind, string description, string? result)
        : this(kind, null, HostedToolStatuses.ByName(result is null ? "InProgress" : "Completed"), description, result, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HostedToolActivity"/> class.</summary>
    /// <param name="kind">The kind of hosted tool.</param>
    /// <param name="callId">The id the provider gave the call, the same on every activity of it; <see langword="null"/> when the provider gives none.</param>
    /// <param name="status">Where the call stands.</param>
    /// <param name="description">What the tool did, for example the query it ran.</param>
    /// <param name="result">
    /// What it found as text, or for a failed call the provider's own words about the failure; <see langword="null"/> when it has nothing to say in text.
    /// </param>
    /// <param name="image">
    /// The image the tool made, or <see langword="null"/> when it made none. An image on a call still in progress is a preview the provider streams while it
    /// draws; the image of the call is the one on its activity that ended with success.
    /// </param>
    public HostedToolActivity(IHostedToolKind kind, string? callId, IHostedToolStatus status, string description, string? result, ImagePart? image)
    {
        Kind = kind;
        CallId = callId;
        Status = status;
        Description = description;
        Result = result;
        Image = image;
    }

    /// <summary>Gets the kind of hosted tool.</summary>
    public IHostedToolKind Kind { get; }

    /// <summary>Gets the id the provider gave the call, the same on every activity of it, or <see langword="null"/> when the provider gives none.</summary>
    public string? CallId { get; }

    /// <summary>Gets where the call stands.</summary>
    public IHostedToolStatus Status { get; }

    /// <summary>Gets what the tool did.</summary>
    public string Description { get; }

    /// <summary>
    /// Gets what the tool found as text, or for a failed call the provider's own words about the failure; <see langword="null"/> when it has nothing to say
    /// in text.
    /// </summary>
    public string? Result { get; }

    /// <summary>
    /// Gets the image the tool made, with its media type and its bytes, or <see langword="null"/> when it made none. A provider that delivers the image as
    /// base64 decodes it into the bytes. On a call still in progress it is a preview; the image of the call is the one on its activity that ended with success.
    /// </summary>
    public ImagePart? Image { get; }
}

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

/// <summary>One parsed ResellerClub answer: what it says, and whether it reports a failure.</summary>
internal sealed class ResellerClubReply
{
    /// <summary>Initializes the reply.</summary>
    /// <param name="root">The whole answer.</param>
    /// <param name="errorText">
    /// The sentence of a failed call, or <see langword="null"/> when the answer reports no failure or gives no
    /// sentence.
    /// </param>
    /// <param name="isError"><see langword="true"/> when the answer reports a failure.</param>
    public ResellerClubReply(ResellerClubJsonObject root, string? errorText, bool isError)
    {
        Root = root;
        ErrorText = errorText;
        IsError = isError;
    }

    /// <summary>Gets the whole answer.</summary>
    public ResellerClubJsonObject Root { get; }

    /// <summary>
    /// Gets the sentence of a failed call, or <see langword="null"/>. It is read for classification only and never kept
    /// or passed on.
    /// </summary>
    public string? ErrorText { get; }

    /// <summary>Gets a value that tells whether the answer reports a failure.</summary>
    public bool IsError { get; }
}

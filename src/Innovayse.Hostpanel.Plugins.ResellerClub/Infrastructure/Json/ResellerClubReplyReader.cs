using System.Text.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

/// <summary>Reads the JSON a ResellerClub call answers, in the one place the shape of a failure is known.</summary>
internal static class ResellerClubReplyReader
{
    /// <summary>Reads one answer.</summary>
    /// <param name="path">The path of the call, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer, for the failure message.</param>
    /// <param name="body">The answer body.</param>
    /// <returns>The parsed answer. A failure is a member of it, not an exception.</returns>
    /// <exception cref="ResellerClubApiException">The body is not JSON.</exception>
    public static ResellerClubReply Read(string path, int httpStatus, string body)
    {
        return TryRead(body) ?? throw new ResellerClubApiException(path, httpStatus, ResellerClubApiFault.NotJson);
    }

    /// <summary>Reads one answer that may legitimately not be JSON, as the body of a server error often is.</summary>
    /// <param name="body">The answer body.</param>
    /// <returns>The parsed answer, or <see langword="null"/> when the body is not JSON.</returns>
    public static ResellerClubReply? TryRead(string body)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            // The clone outlives the document, which is released here.
            var root = new ResellerClubJsonObject(document.RootElement.Clone());
            var failed = string.Equals(
                root.Text(ResellerClubFields.Status),
                ResellerClubFields.StatusError,
                StringComparison.OrdinalIgnoreCase);
            var sentence = root.Text(ResellerClubFields.Message) ?? root.Text(ResellerClubFields.Error);
            return new ResellerClubReply(root, failed ? sentence : null, failed);
        }
    }
}

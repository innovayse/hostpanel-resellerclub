using System.Text;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

/// <summary>
/// Reads the body of an answer into text without ever holding more than <see cref="MaxBytes"/> of it, so an answer
/// that is far longer than any the API gives cannot exhaust the memory of the host.
/// </summary>
internal static class ResellerClubBodyReader
{
    /// <summary>
    /// The most bytes of one answer the plugin reads: 16 MiB. The longest answer the plugin asks for is the cost
    /// price list of every product, which is a few megabytes at most, so the limit leaves ample room and still stops
    /// a runaway body.
    /// </summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>How many bytes are taken from the stream in one read.</summary>
    private const int ChunkBytes = 81920;

    /// <summary>Reads the body of an answer.</summary>
    /// <param name="path">The path of the call, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer, for the failure message.</param>
    /// <param name="content">The content of a response that was received with its headers only.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body as UTF-8 text.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The declared length or the bytes that arrive are more than <see cref="MaxBytes"/>.
    /// </exception>
    public static async Task<string> ReadAsync(
        string path,
        int httpStatus,
        HttpContent content,
        CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxBytes)
        {
            throw new ResellerClubApiException(path, httpStatus, ResellerClubApiFault.TooLarge);
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var collected = new MemoryStream();
        var chunk = new byte[ChunkBytes];
        for (var read = await stream.ReadAsync(chunk, ct); read > 0; read = await stream.ReadAsync(chunk, ct))
        {
            // The declared length can be missing or wrong, so the bytes that arrive are counted too.
            if (collected.Length + read > MaxBytes)
            {
                throw new ResellerClubApiException(path, httpStatus, ResellerClubApiFault.TooLarge);
            }

            collected.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(collected.GetBuffer(), 0, (int)collected.Length);
    }
}

using System.Net;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// The content of a response that does not declare its length, as a chunked answer does, so the length of what arrives
/// is only known by reading it. It also remembers whether anything read it.
/// </summary>
internal sealed class UnknownLengthContent : HttpContent
{
    /// <summary>The bytes the content delivers.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes the content.</summary>
    /// <param name="bytes">The bytes the content delivers.</param>
    public UnknownLengthContent(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>Gets a value that tells whether the body was read.</summary>
    public bool WasRead { get; private set; }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        WasRead = true;
        return stream.WriteAsync(_bytes, 0, _bytes.Length);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}

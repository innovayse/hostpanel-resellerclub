namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// A handler that answers every request with what a function says, so a test can arrange any answer of the registrar,
/// including a broken one.
/// </summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    /// <summary>The function that makes the answer.</summary>
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

    /// <summary>Initializes the handler.</summary>
    /// <param name="answer">Makes the answer to a request; it may throw to stand for a connection that failed.</param>
    public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _answer = answer;
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(_answer(request));
    }
}

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// A handler that answers every request with what a function says, so a test can arrange any answer of the registrar,
/// including a broken one or one that never comes.
/// </summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    /// <summary>The function that makes the answer.</summary>
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _answer;

    /// <summary>Initializes the handler with an answer that is ready at once.</summary>
    /// <param name="answer">
    /// Makes the answer to a request; it may throw to stand for a connection that failed. An answer that names no
    /// request message gets the request it answers, as a real connection sets it.
    /// </param>
    public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
        : this((request, _) => Task.FromResult(answer(request)))
    {
    }

    /// <summary>Initializes the handler with an answer that can wait, for instance for ever.</summary>
    /// <param name="answer">
    /// Makes the answer to a request and honours the token it is given; the answer follows the same rule about the
    /// request message as in the other constructor.
    /// </param>
    public StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer)
    {
        _answer = answer;
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await _answer(request, cancellationToken);
        response.RequestMessage ??= request;
        return response;
    }
}

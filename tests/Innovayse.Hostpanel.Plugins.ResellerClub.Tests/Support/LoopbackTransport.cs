using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// The host's transport as the SDK 3.7.0 requires it: a real client that does not follow redirects. It reaches the
/// loopback address, so the redirect check of the SDK can talk to its own local listener.
/// </summary>
internal sealed class LoopbackTransport : IPanelTransport
{
    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        return new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
    }
}

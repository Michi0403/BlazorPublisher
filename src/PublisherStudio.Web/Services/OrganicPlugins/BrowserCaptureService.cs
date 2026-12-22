using Microsoft.JSInterop;
using System.Text;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Reads one user-selected browser capture without changing the circuit's message limit.</summary>
/// <param name="js">Browser connection for the requesting circuit.</param>
/// <param name="logger">Logs only the failure type.</param>
public sealed class BrowserCaptureService(IJSRuntime js, ILogger<BrowserCaptureService> logger)
{
    /// <summary>Obtain a single approved still or recording through the native source picker.</summary>
    public async Task<string> ReadAsync(bool record = false, int seconds = 0, bool audio = false)
    {
        try
        {
            await using var reference = await js.InvokeAsync<IJSStreamReference>(
                "publisherSecureCapture.transfer", record, seconds, audio).ConfigureAwait(true);
            await using var source = await reference.OpenReadStreamAsync(OrganicWireProtocol.MaximumMessageBytes).ConfigureAwait(true);
            using var reader = new StreamReader(source, Encoding.UTF8);
            return await reader.ReadToEndAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Browser capture did not complete ({Failure}).", ex.GetType().Name);
            throw;
        }
    }
}

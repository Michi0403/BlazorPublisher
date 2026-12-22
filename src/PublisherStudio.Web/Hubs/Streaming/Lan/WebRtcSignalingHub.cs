using System.Net.WebSockets;

namespace PublisherStudio.Hubs.Streaming.Lan;

/// <summary>
/// WebSocket entry point for the renderer-side WebRTC signaling connection. Signaling state
/// and session lookup remain reusable services; the hub exposes the persistent connection role.
/// </summary>
/// <param name="useCases">Use cases value supplied to the web rtc signaling hub operation and used when producing its result.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class WebRtcSignalingHub(ILogger<WebRtcSignalingHub> diagnosticLogger, StreamingIngestUseCases useCases)
{
    /// <summary>
    /// Determines whether publish for <see cref="WebRtcSignalingHub"/>, keeping the operation consistent with the state and invariants of the surrounding web rtc signaling hub workflow.
    /// </summary>
    /// <param name="sessionId">Identifier of the session to use for this operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public bool CanPublish(Guid sessionId)
    {
        try
        {
            return useCases.CanPublishWebRtc(sessionId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("WebRtcSignalingHub.CanPublish failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs run publisher for <see cref="WebRtcSignalingHub"/>, keeping the operation consistent with the state and invariants of the surrounding web rtc signaling hub workflow.
    /// </summary>
    /// <param name="sessionId">Identifier of the session to use for this operation.</param>
    /// <param name="socket">Socket value supplied to the web rtc signaling hub operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public Task<bool> RunPublisherAsync(
        Guid sessionId,
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        try
        {
            return useCases.RunWebRtcPublisherAsync(sessionId, socket, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("WebRtcSignalingHub.RunPublisherAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

namespace PublisherStudio.HostedServices.Streaming;

/// <summary>
/// Owns application-lifetime startup and shutdown for the reusable global-hotkey service.
/// Hotkey registration, event queues and Windows interop remain in Services so controllers,
/// UI orchestration and other hosted services can reuse the same capability.
/// </summary>
/// <param name="hotkeys">Global hotkey service dependency used by the global hotkey workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class GlobalHotkeyHostedService(ILogger<GlobalHotkeyHostedService> diagnosticLogger, GlobalHotkeyService hotkeys) : IHostedService
{
    /// <summary>
    /// Performs start as part of the global hotkey service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The task start async cancellation token cancellation token hotkeys produced by the operation.</returns>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            return hotkeys.StartAsync(cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GlobalHotkeyHostedService.StartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs stop as part of the global hotkey service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The task stop async cancellation token cancellation token hotkeys produced by the operation.</returns>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            return hotkeys.StopAsync(cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GlobalHotkeyHostedService.StopAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

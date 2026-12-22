using Microsoft.AspNetCore.Mvc;

namespace PublisherStudio.Controllers.Streaming.UseCases;

/// <summary>
/// Exposes the streaming runtime application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="useCases">Use cases value supplied to the streaming runtime operation and used when producing its result.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/mediahost")]
public sealed class StreamingRuntimeController(ILogger<StreamingRuntimeController> diagnosticLogger, StreamingRuntimeUseCases useCases) : ControllerBase
{
    /// <summary>
    /// Stores the internal use cases state used by <see cref="StreamingRuntimeController"/> while executing its surrounding workflow.
    /// </summary>
    private readonly StreamingRuntimeUseCases _useCases = useCases;

    /// <summary>
    /// Retrieves capabilities for the streaming runtime API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("capabilities")]
    public IActionResult GetCapabilities()
    {
        try
        {
            return Ok(_useCases.GetCapabilities());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StreamingRuntimeController.GetCapabilities failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Discovers devices for the streaming runtime API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <param name="ffmpegPath">Ffmpeg path value supplied to the streaming runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("devices")]
    public async Task<IActionResult> DiscoverDevices(
        [FromQuery] string? ffmpegPath,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _useCases.DiscoverDevicesAsync(ffmpegPath, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StreamingRuntimeController.DiscoverDevices failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves now playing for the streaming runtime API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <param name="directory">Directory value supplied to the streaming runtime operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("now-playing")]
    public IActionResult GetNowPlaying([FromQuery] string? directory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory)) return BadRequest(new { error = "A directory is required." });
            var metadata = _useCases.ReadNowPlaying(directory);
            return metadata is null ? NoContent() : Ok(metadata);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StreamingRuntimeController.GetNowPlaying failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

using Microsoft.AspNetCore.Mvc;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services.Automation;
using PublisherStudio.Services.OrganicPlugins;

namespace PublisherStudio.Controllers;

/// <summary>
/// Exposes the automation input application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="input">User input automation service dependency used by the automation input workflow to provide the corresponding application capability.</param>
/// <param name="connection">Local gpt connection service dependency used by the automation input workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/automation/input")]
public sealed class AutomationInputController(ILogger<AutomationInputController> diagnosticLogger, IUserInputAutomationService input, ILocalGptConnectionService connection) : ControllerBase
{
    /// <summary>
    /// Returns the list projection for the automation input API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet]
    public ActionResult<IReadOnlyList<BrowserAutomationCommand>> List()
    {
        try
        {
            return Ok(input.GetAll());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationInputController.List failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the enqueue projection for the automation input API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="command">Command value supplied to the automation input operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost]
    public ActionResult<BrowserAutomationCommand> Enqueue([FromBody] BrowserAutomationCommand command)
    {
        try
        {
            if (!connection.State.IsLinked) return Conflict("Browser automation requires an explicitly linked LocalGPT peer.");
            try
            {
                return Accepted(input.Enqueue(command));
            }
            catch (InvalidOperationException exception)
            {
                return Conflict(exception.Message);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationInputController.Enqueue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the pending projection for the automation input API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="tabId">Unique identifier of the enabled browser document.</param>
    /// <param name="maximum">Maximum value supplied to the automation input operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("pending")]
    public ActionResult<IReadOnlyList<BrowserAutomationCommand>> Pending([FromQuery] Guid tabId, [FromQuery] int maximum = 25)
    {
        try
        {
            if (tabId == Guid.Empty) return BadRequest("A browser tabId is required.");
            return connection.State.IsLinked ? Ok(input.ClaimPending(tabId, maximum)) : Ok(Array.Empty<BrowserAutomationCommand>());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationInputController.Pending failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the complete projection for the automation input API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="tabId">Browser document completing its own claimed command.</param>
    /// <param name="completion">Completion value supplied to the automation input operation and used when producing its result.</param>
    [HttpPost("{id:guid}/complete")]
    public IActionResult Complete(Guid id, [FromQuery] Guid tabId, [FromBody] AutomationCompletion completion)
    {
        try
        {
            if (!connection.State.IsLinked) return Conflict("Browser automation requires an explicitly linked LocalGPT peer.");
            if (tabId == Guid.Empty) return BadRequest("A browser tabId is required.");
            return input.Complete(id, tabId, completion) ? NoContent() : NotFound();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationInputController.Complete failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Determines whether cel for the automation input API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    [HttpDelete("{id:guid}")]
    public IActionResult Cancel(Guid id)
    {
        try
        {
            return input.Cancel(id) ? NoContent() : NotFound();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationInputController.Cancel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>
/// Exposes the automation screenshot application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="screenshots">Screenshot capture service dependency used by the automation screenshot workflow to provide the corresponding application capability.</param>
/// <param name="connection">Local gpt connection service dependency used by the automation screenshot workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/automation/screenshots")]
public sealed class AutomationScreenshotController(ILogger<AutomationScreenshotController> diagnosticLogger, IScreenshotCaptureService screenshots, ILocalGptConnectionService connection) : ControllerBase
{
    /// <summary>
    /// Returns the list projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet]
    public ActionResult<IReadOnlyList<BrowserScreenshotRequest>> List()
    {
        try
        {
            return Ok(screenshots.GetAll());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.List failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the enqueue projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost]
    public ActionResult<BrowserScreenshotRequest> Enqueue([FromBody] BrowserScreenshotRequest request)
    {
        try
        {
            if (!connection.State.IsLinked) return Conflict("Browser screenshot automation requires an explicitly linked LocalGPT peer.");
            return Accepted(screenshots.Enqueue(request));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Enqueue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the pending projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="maximum">Maximum value supplied to the automation screenshot operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("pending")]
    public ActionResult<IReadOnlyList<BrowserScreenshotRequest>> Pending([FromQuery] int maximum = 5)
    {
        try
        {
            return connection.State.IsLinked ? Ok(screenshots.ClaimPending(maximum)) : Ok(Array.Empty<BrowserScreenshotRequest>());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Pending failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the complete projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="completion">Completion value supplied to the automation screenshot operation and used when producing its result.</param>
    [HttpPost("{id:guid}/complete")]
    [DisableRequestSizeLimit]
    public IActionResult Complete(Guid id, [FromBody] ScreenshotCompletion completion)
    {
        try
        {
            return screenshots.Complete(id, completion) ? NoContent() : NotFound();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Complete failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the get projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("{id:guid}")]
    public ActionResult<BrowserScreenshotRequest> Get(Guid id)
    {
        try
        {
            return screenshots.TryGet(id, out var request) ? Ok(request) : NotFound();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Get failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the download projection for the automation screenshot API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("{id:guid}/file")]
    public IActionResult Download(Guid id)
    {
        try
        {
            if (!screenshots.TryGet(id, out var request) || request.Status != AutomationRequestStatus.Completed || string.IsNullOrWhiteSpace(request.DataUrl)) return NotFound();
            var separator = request.DataUrl.IndexOf(',');
            if (separator < 0) return BadRequest("The browser returned an invalid screenshot data URL.");
            var metadata = request.DataUrl[..separator];
            var mimeType = metadata.Split(';', 2)[0].Replace("data:", string.Empty, StringComparison.OrdinalIgnoreCase);
            var bytes = Convert.FromBase64String(request.DataUrl[(separator + 1)..]);
            return File(bytes, mimeType, $"PublisherStudio-{id}.{(mimeType.Contains("jpeg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png")}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Download failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Determines whether cel for the automation screenshot API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    [HttpDelete("{id:guid}")]
    public IActionResult Cancel(Guid id)
    {
        try
        {
            return screenshots.Cancel(id) ? NoContent() : NotFound();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationScreenshotController.Cancel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}


/// <summary>
/// Exposes the automation runtime application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="connection">Local gpt connection service dependency used by the automation runtime workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/automation/runtime")]
public sealed class AutomationRuntimeController(ILogger<AutomationRuntimeController> diagnosticLogger, ILocalGptConnectionService connection) : ControllerBase
{
    /// <summary>
    /// Returns the status projection for the automation runtime API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("status")]
    public IActionResult Status()
    {
        try
        {
            return Ok(new
    {
        Linked = connection.State.IsLinked,
        Connected = connection.State.IsConnected,
        PeerId = connection.State.PeerId
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AutomationRuntimeController.Status failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>
/// Exposes the domain context application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="context">Business object context service dependency used by the domain context workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/domain-context")]
public sealed class DomainContextController(ILogger<DomainContextController> diagnosticLogger, IBusinessObjectContextService context) : ControllerBase
{
    /// <summary>
    /// Returns the get projection for the domain context API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet]
    public ActionResult<BusinessObjectContextSnapshot> Get()
    {
        try
        {
            return Ok(context.CreateSnapshot());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("DomainContextController.Get failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

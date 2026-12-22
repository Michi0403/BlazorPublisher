using Microsoft.AspNetCore.Mvc;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services.OpenScad;

namespace PublisherStudio.Controllers;

/// <summary>
/// Exposes the open OpenSCAD application operations through PublisherStudio's web/API boundary and delegates domain work to the corresponding services.
/// </summary>
/// <param name="catalog">Open openscad catalog service dependency used by the open OpenSCAD workflow to provide the corresponding application capability.</param>
/// <param name="documents">Open openscad document service dependency used by the open OpenSCAD workflow to provide the corresponding application capability.</param>
/// <param name="videoLayers">Open openscad video layer adapter dependency used by the open OpenSCAD workflow to provide the corresponding application capability.</param>
/// <param name="values">Open openscad value formatter dependency used by the open OpenSCAD workflow to provide the corresponding application capability.</param>
/// <param name="nodes">Open openscad node factory service dependency used by the open OpenSCAD workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/openscad")]
public sealed class OpenScadController(ILogger<OpenScadController> diagnosticLogger, IOpenScadCatalogService catalog, IOpenScadDocumentService documents, IOpenScadVideoLayerAdapter videoLayers, IOpenScadValueFormatter values, IOpenScadNodeFactoryService nodes) : ControllerBase
{
    /// <summary>
    /// Returns the default node projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="kind">Kind value supplied to the open OpenSCAD operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("nodes/{kind}/default")]
    public ActionResult<OpenScadNode> DefaultNode(string kind)
    {
        try
        {
            try { return Ok(nodes.Create(kind)); }
            catch (ArgumentException exception) { return BadRequest(exception.Message); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.DefaultNode failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the catalog projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("catalog")]
    public ActionResult<IReadOnlyList<OpenScadNodeDefinition>> Catalog()
    {
        try
        {
            return Ok(catalog.GetDefinitions());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Catalog failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }


    /// <summary>
    /// Returns the format value projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="value">Value value supplied to the open OpenSCAD operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("format-value")]
    public ActionResult<string> FormatValue([FromBody] OpenScadValue value)
    {
        try
        {
            return Ok(values.Format(value));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.FormatValue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the identifier projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="value">Value value supplied to the open OpenSCAD operation and used when producing its result.</param>
    /// <param name="fallback">Fallback value supplied to the open OpenSCAD operation and used when producing its result.</param>
    [HttpGet("identifier")]
    public ActionResult<string> Identifier([FromQuery] string value, [FromQuery] string fallback = "part")
    {
        try
        {
            return Ok(values.Identifier(value, fallback));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Identifier failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the quote projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="value">Value value supplied to the open OpenSCAD operation and used when producing its result.</param>
    [HttpGet("quote")]
    public ActionResult<string> Quote([FromQuery] string value)
    {
        try
        {
            return Ok(values.Quote(value));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Quote failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the example projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("example")]
    public ActionResult<OpenScadDocument> Example()
    {
        try
        {
            return Ok(documents.CreateExampleDocument());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Example failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the validate projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="document">Document value supplied to the open OpenSCAD operation and used when producing its result.</param>
    [HttpPost("validate")]
    public ActionResult<OpenScadValidationResult> Validate([FromBody] OpenScadDocument document)
    {
        try
        {
            return Ok(documents.Validate(document));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Validate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the generate projection for the open OpenSCAD API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    /// <param name="document">Document value supplied to the open OpenSCAD operation and used when producing its result.</param>
    [HttpPost("generate")]
    public ActionResult<OpenScadGenerationResult> Generate([FromBody] OpenScadDocument document)
    {
        try
        {
            return Ok(documents.Generate(document));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.Generate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Generates video layer for the open OpenSCAD API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <param name="layer">Layer value supplied to the open OpenSCAD operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("video-layer")]
    public ActionResult<OpenScadGenerationResult> GenerateVideoLayer([FromBody] VideoEffectLayer layer)
    {
        try
        {
            return Ok(new OpenScadGenerationResult
    {
        Script = videoLayers.CreateScript(layer), UsesAnimation = layer.AnimateMorph, RequiresNativeRender = true
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OpenScadController.GenerateVideoLayer failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

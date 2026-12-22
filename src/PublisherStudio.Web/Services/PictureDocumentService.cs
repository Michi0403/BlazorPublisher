using System.Text.Json;
using System.Text.Json.Serialization;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services;

/// <summary>
/// Coordinates picture document behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
public sealed class PictureDocumentService(ILogger<PictureDocumentService> diagnosticLogger)
{
    /// <summary>
    /// Stores the internal options state used by <see cref="PictureDocumentService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Reads browser SVG imports using the same numeric and named enum support as saved pictures.</summary>
    /// <param name="payload">The browser's import result before the active editor state changes.</param>
    /// <returns>A complete picture with supported layer blend modes.</returns>
    public PictureImportResult ReadImport(JsonElement payload)
    {
        try
        {
            var imported = payload.Deserialize<PictureImportResult>(_options);
            if (imported?.Document?.Layers is not { } layers ||
                layers.Any(layer => layer is null || !Enum.IsDefined(layer.BlendMode)))
                throw new PictureImportException();
            return imported;
        }
        catch (JsonException)
        {
            diagnosticLogger.LogWarning("Rejected an incompatible picture import before changing the active document.");
            throw new PictureImportException();
        }
    }

    /// <summary>
    /// Performs serialize as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="document">Document value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    public string Serialize(PictureDocument document) {
    try
    {
        return JsonSerializer.Serialize(document, _options);
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.Serialize failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs deserialize as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="json">Json value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The picture document produced by the operation.</returns>
    public PictureDocument Deserialize(string json)
    {
    try
    {
            var document = JsonSerializer.Deserialize<PictureDocument>(json, _options)
                ?? throw new InvalidDataException("The picture document is empty or invalid.");
            Normalize(document);
            return document;
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.Deserialize failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs clone as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="document">Document value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The picture document produced by the operation.</returns>
    public PictureDocument Clone(PictureDocument document) {
    try
    {
        return Deserialize(Serialize(document));
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.Clone failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Creates the bounded render view of one animation frame while retaining the
    /// canonical editable document, all layer metadata, and animation timing.
    /// Large GIF frame payloads are transported only for the requested frame;
    /// common raster, vector, effect, and paint layers remain visible in each frame.
    /// </summary>
    /// <param name="document">Authoritative editable picture document.</param>
    /// <param name="frameIndex">Requested zero-based animation frame.</param>
    /// <returns>A render-only projection without other frames' raster payloads.</returns>
    public PictureDocument CreateFrameRenderProjection(PictureDocument document, int frameIndex)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(document);
            if (document.AnimationFrameDelaysMs.Count == 0) return document;
            if (frameIndex < 0 || frameIndex >= document.AnimationFrameDelaysMs.Count)
                throw new ArgumentOutOfRangeException(nameof(frameIndex));

            return new PictureDocument
            {
                Id = document.Id,
                Name = document.Name,
                FormatVersion = document.FormatVersion,
                WidthPx = document.WidthPx,
                HeightPx = document.HeightPx,
                Background = document.Background,
                Zoom = document.Zoom,
                GridVisible = document.GridVisible,
                SnapToGrid = document.SnapToGrid,
                GridSpacingPx = document.GridSpacingPx,
                AnimationFrameDelaysMs = document.AnimationFrameDelaysMs,
                ActiveAnimationFrame = frameIndex,
                AnimationLoopCount = document.AnimationLoopCount,
                Layers = document.Layers.Where(layer => layer.AnimationFrameIndex < 0 ||
                    layer.AnimationFrameIndex == frameIndex).ToList()
            };
        }
        catch (Exception ex)
        {
            diagnosticLogger.LogError("PictureDocumentService.CreateFrameRenderProjection failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Reconciles GIF timing with the actual ordered, independently editable frame layers
    /// after a layer is added, copied, moved, or removed. Static layers retain their own
    /// positions, effects and content; no GIF action rewrites them.
    /// </summary>
    /// <param name="document">The authoritative picture document.</param>
    /// <param name="preferredLayerId">The selected frame that should remain active, when present.</param>
    public void SynchronizeAnimationFrameLayers(PictureDocument document, Guid? preferredLayerId)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(document);
            var frames = document.Layers.Where(layer => layer.AnimationFrameIndex >= 0 &&
                !layer.AnimationFrameIsOverlay).ToList();
            if (frames.Count > 500)
                throw new InvalidDataException("An animated GIF may contain no more than 500 editable frames.");
            if (frames.Count == 0)
            {
                document.Layers.RemoveAll(layer => layer.AnimationFrameIsOverlay);
                document.AnimationFrameDelaysMs.Clear();
                document.ActiveAnimationFrame = 0;
                return;
            }

            // Capture the former frame identity before assigning new sequential indices.
            // Duplicates inherit the source frame's duration; reordering moves duration
            // with its frame instead of silently changing playback timing.
            var formerActive = document.Layers.FirstOrDefault(layer =>
                layer.AnimationFrameIndex == document.ActiveAnimationFrame && layer.AnimationFrameIndex >= 0);
            var oldDelays = document.AnimationFrameDelaysMs.ToArray();
            var newDelays = frames.Select(layer =>
                layer.AnimationFrameIndex < oldDelays.Length
                    ? Math.Clamp(oldDelays[layer.AnimationFrameIndex], 20, 655350)
                    : 100).ToList();
            var oldIndices = frames.Select(layer => layer.AnimationFrameIndex).ToArray();
            // Overlay paint layers follow their former frame identity during reorder.
            // Remove orphan overlays if their parent frame was deleted.
            var overlays = document.Layers.Where(layer => layer.AnimationFrameIsOverlay).ToList();
            foreach (var overlay in overlays)
            {
                var nextIndex = Array.IndexOf(oldIndices, overlay.AnimationFrameIndex);
                if (nextIndex < 0) document.Layers.Remove(overlay);
                else overlay.AnimationFrameIndex = nextIndex;
            }
            for (var index = 0; index < frames.Count; index++)
                frames[index].AnimationFrameIndex = index;
            document.AnimationFrameDelaysMs = newDelays;

            var selectedFrame = frames.FirstOrDefault(layer => layer.Id == preferredLayerId)
                ?? (formerActive is null ? null : frames.FirstOrDefault(layer => layer.Id == formerActive.Id))
                ?? frames[0];
            document.ActiveAnimationFrame = selectedFrame.AnimationFrameIndex;
        }
        catch (Exception ex)
        {
            diagnosticLogger.LogError("PictureDocumentService.SynchronizeAnimationFrameLayers failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Adds raster layer as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="document">Document value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="dataUrl">Data url value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="naturalWidth">Natural width value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="naturalHeight">Natural height value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="centerX">Center x value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="centerY">Center y value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The raster picture layer produced by the operation.</returns>
    public RasterPictureLayer AddRasterLayer(
        PictureDocument document,
        string dataUrl,
        string name,
        int naturalWidth = 0,
        int naturalHeight = 0,
        double? centerX = null,
        double? centerY = null)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(document);
            if (string.IsNullOrWhiteSpace(dataUrl))
                throw new InvalidDataException("The picture layer does not contain image data.");

            Normalize(document);
            var sourceWidth = naturalWidth > 0 ? naturalWidth : document.WidthPx;
            var sourceHeight = naturalHeight > 0 ? naturalHeight : document.HeightPx;
            var size = FitSize(sourceWidth, sourceHeight, document.WidthPx * .72, document.HeightPx * .72);
            var layer = new RasterPictureLayer
            {
                Name = NextLayerName(document, string.IsNullOrWhiteSpace(name) ? "Picture" : Path.GetFileNameWithoutExtension(name)),
                DataUrl = dataUrl,
                Width = size.Width,
                Height = size.Height,
                X = Math.Clamp((centerX ?? document.WidthPx / 2d) - size.Width / 2d, -size.Width + 1, document.WidthPx - 1),
                Y = Math.Clamp((centerY ?? document.HeightPx / 2d) - size.Height / 2d, -size.Height + 1, document.HeightPx - 1)
            };
            document.Layers.Add(layer);
            return layer;
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.AddRasterLayer failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs normalize as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="document">Document value supplied to the picture document operation and used when producing its result.</param>
    public void Normalize(PictureDocument document)
    {
    try
    {
            document.FormatVersion = "1.5";
            document.WidthPx = Math.Clamp(document.WidthPx, 16, 8192);
            document.HeightPx = Math.Clamp(document.HeightPx, 16, 8192);
            document.Zoom = Math.Clamp(document.Zoom <= 0 ? .65 : document.Zoom, .05, 4);
            document.GridSpacingPx = Math.Clamp(document.GridSpacingPx <= 0 ? 25 : document.GridSpacingPx, 2, 1000);
            document.Background = string.IsNullOrWhiteSpace(document.Background) ? "transparent" : document.Background;
            document.Layers ??= [];
            document.AnimationFrameDelaysMs ??= [];
            if (document.AnimationFrameDelaysMs.Count > 500)
                document.AnimationFrameDelaysMs = document.AnimationFrameDelaysMs.Take(500).ToList();
            for (var index = 0; index < document.AnimationFrameDelaysMs.Count; index++)
                document.AnimationFrameDelaysMs[index] = Math.Clamp(document.AnimationFrameDelaysMs[index], 20, 655350);
            document.ActiveAnimationFrame = Math.Clamp(document.ActiveAnimationFrame, 0,
                Math.Max(0, document.AnimationFrameDelaysMs.Count - 1));
            document.AnimationLoopCount = Math.Clamp(document.AnimationLoopCount, 0, 65535);

            foreach (var layer in document.Layers)
            {
                layer.Name = string.IsNullOrWhiteSpace(layer.Name) ? layer.Kind.ToString() : layer.Name;
                layer.AnimationFrameIndex = Math.Clamp(layer.AnimationFrameIndex, -1,
                    Math.Max(-1, document.AnimationFrameDelaysMs.Count - 1));
                layer.GroupPath = layer.GroupPath?.Trim() ?? string.Empty;
                layer.Width = Math.Clamp(layer.Width <= 0 ? 1 : layer.Width, 1, 16384);
                layer.Height = Math.Clamp(layer.Height <= 0 ? 1 : layer.Height, 1, 16384);
                layer.Rotation = NormalizeAngle(layer.Rotation);
                layer.Opacity = Math.Clamp(layer.Opacity, 0, 1);
                layer.Brightness = Math.Clamp(layer.Brightness, 0, 3);
                layer.Contrast = Math.Clamp(layer.Contrast, 0, 3);
                layer.Saturation = Math.Clamp(layer.Saturation, 0, 3);
                layer.HueRotation = Math.Clamp(layer.HueRotation, -360, 360);
                layer.Blur = Math.Clamp(layer.Blur, 0, 100);
                layer.Grayscale = Math.Clamp(layer.Grayscale, 0, 1);
                layer.Sepia = Math.Clamp(layer.Sepia, 0, 1);
                layer.Invert = Math.Clamp(layer.Invert, 0, 1);
                layer.ClipPolygon ??= [];
                if (layer.ClipPolygon.Count > 2048) layer.ClipPolygon = layer.ClipPolygon.Take(2048).ToList();
                foreach (var point in layer.ClipPolygon)
                {
                    point.X = Math.Clamp(point.X, -16384, 32768);
                    point.Y = Math.Clamp(point.Y, -16384, 32768);
                }
                if (layer.ClipPolygon.Count is > 0 and < 3) layer.ClipPolygon.Clear();

                switch (layer)
                {
                    case RasterPictureLayer raster:
                        raster.TintOpacity = Math.Clamp(raster.TintOpacity, 0, 1);
                        raster.ColorizeTolerance = Math.Clamp(raster.ColorizeTolerance, 0, 255);
                        raster.ColorizeStrength = Math.Clamp(raster.ColorizeStrength, 0, 1);
                        raster.ColorizeSourceColor = string.IsNullOrWhiteSpace(raster.ColorizeSourceColor) ? "#ffffff" : raster.ColorizeSourceColor;
                        raster.ColorizeTargetColor = string.IsNullOrWhiteSpace(raster.ColorizeTargetColor) ? "#dc2626" : raster.ColorizeTargetColor;
                        break;
                    case TextPictureLayer text:
                        text.FontSizePx = Math.Clamp(text.FontSizePx <= 0 ? 48 : text.FontSizePx, 4, 1024);
                        text.OutlineWidthPx = Math.Clamp(text.OutlineWidthPx, 0, 64);
                        text.ShadowBlurPx = Math.Clamp(text.ShadowBlurPx, 0, 200);
                        break;
                    case ShapePictureLayer shape:
                        shape.StrokeWidthPx = Math.Clamp(shape.StrokeWidthPx, 0, 200);
                        shape.CornerRadiusPx = Math.Clamp(shape.CornerRadiusPx, 0, 2000);
                        shape.PathPoints ??= [];
                        if (shape.PathPoints.Count > 20000) shape.PathPoints = shape.PathPoints.Take(20000).ToList();
                        foreach (var point in shape.PathPoints)
                        {
                            point.X = Math.Clamp(point.X, -16384, 32768);
                            point.Y = Math.Clamp(point.Y, -16384, 32768);
                        }
                        if (shape.Shape == PictureShapeKind.Path && shape.PathPoints.Count < 2)
                            shape.Shape = PictureShapeKind.Freeform;
                        break;
                    case SvgPictureLayer vector:
                        vector.SvgMarkup = NormalizeSvgMarkup(vector.SvgMarkup);
                        vector.SourceFormat = string.IsNullOrWhiteSpace(vector.SourceFormat) ? "SVG" : vector.SourceFormat.Trim();
                        vector.SourceElementId = vector.SourceElementId?.Trim() ?? string.Empty;
                        break;
                    case RenderPictureLayer render:
                        render.Detail = Math.Clamp(render.Detail, 1, 8);
                        render.Scale = Math.Clamp(render.Scale <= 0 ? 90 : render.Scale, 4, 2000);
                        render.Softness = Math.Clamp(render.Softness, 0, 1);
                        render.RenderContrast = Math.Clamp(render.RenderContrast <= 0 ? 1 : render.RenderContrast, .1, 5);
                        render.StripeWidthPx = Math.Clamp(render.StripeWidthPx <= 0 ? 32 : render.StripeWidthPx, 1, 1000);
                        break;
                    case PaintPictureLayer paint:
                        paint.Strokes ??= [];
                        foreach (var stroke in paint.Strokes)
                        {
                            stroke.Color = string.IsNullOrWhiteSpace(stroke.Color) ? "#111827" : stroke.Color;
                            stroke.WidthPx = Math.Clamp(stroke.WidthPx <= 0 ? 1 : stroke.WidthPx, .25, 512);
                            stroke.Opacity = Math.Clamp(stroke.Opacity, 0, 1);
                            stroke.Hardness = Math.Clamp(stroke.Hardness, 0, 1);
                            stroke.Points ??= [];
                            if (stroke.Points.Count > 20000) stroke.Points = stroke.Points.Take(20000).ToList();
                            foreach (var point in stroke.Points)
                            {
                                point.X = Math.Clamp(point.X, -16384, 32768);
                                point.Y = Math.Clamp(point.Y, -16384, 32768);
                            }
                        }
                        break;
                }
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.Normalize failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Normalizes SVG markup as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="markup">Markup value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeSvgMarkup(string? markup)
    {
    try
    {
            if (string.IsNullOrWhiteSpace(markup)) return string.Empty;
            var trimmed = markup.Trim();
            if (!trimmed.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A vector picture layer must contain a standalone SVG document.");
            if (trimmed.Contains("<script", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("javascript:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A vector picture layer contains active SVG content.");
            return trimmed;
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.NormalizeSvgMarkup failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs fit size as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="width">Width value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="height">Height value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="maxWidth">Max width value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="maxHeight">Max height value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The double width double height produced by the operation.</returns>
    private (double Width, double Height) FitSize(double width, double height, double maxWidth, double maxHeight)
    {
        try
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            var scale = Math.Min(maxWidth / width, maxHeight / height);
            if (!double.IsFinite(scale) || scale <= 0) scale = 1;
            return (Math.Max(1, width * scale), Math.Max(1, height * scale));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("PictureDocumentService.FitSize failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs next layer name as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="document">Document value supplied to the picture document operation and used when producing its result.</param>
    /// <param name="requested">Requested value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NextLayerName(PictureDocument document, string requested)
    {
    try
    {
            requested = string.IsNullOrWhiteSpace(requested) ? "Layer" : requested.Trim();
            if (document.Layers.All(layer => !string.Equals(layer.Name, requested, StringComparison.OrdinalIgnoreCase)))
                return requested;
            for (var suffix = 2; suffix < 100_000; suffix++)
            {
                var candidate = $"{requested} {suffix}";
                if (document.Layers.All(layer => !string.Equals(layer.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                    return candidate;
            }
            return $"{requested} {Guid.NewGuid():N}";
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.NextLayerName failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Normalizes angle as part of the picture document service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the picture document operation and used when producing its result.</param>
    /// <returns>The double produced by the operation.</returns>
    private double NormalizeAngle(double value) {
    try
    {
        return (value % 360 + 360) % 360;
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("PictureDocumentService.NormalizeAngle failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
}

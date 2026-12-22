using Microsoft.JSInterop;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Components.Pages;

/// <summary>Handles retrieval and insertion of generated media for the current editor.</summary>
public partial class Editor
{
    private Guid _generatedMediaRequest;
    private string _generatedMediaPeer = string.Empty;
    private Guid _generatedMediaDocument;
    private Guid _generatedMediaPage;
    private string _generatedMediaStatus = string.Empty;
    private readonly Dictionary<(string Peer, Guid Document, Guid Page, string Kind), (int Generation, Guid Request)> _pendingMedia = [];

    private async Task InsertGeneratedMediaAsync()
    {
        if (_mediaAiBusy || !_mediaAiVisible || _generatedMediaRequest == Guid.Empty) return;
        var generation = _mediaAiGeneration;
        if (!IsMediaInsertionTarget(generation))
        {
            _generatedMediaStatus = LT("Return to the page that requested this media before inserting it.");
            return;
        }

        var kind = _mediaAiKind;
        var cancellation = new CancellationTokenSource();
        _mediaAiCancellation = cancellation;
        _mediaAiBusy = true;
        _generatedMediaStatus = LT("Checking LocalGPT for generated media…");
        try
        {
            var asset = await GeneratedMedia.DownloadAsync(_generatedMediaPeer, _generatedMediaRequest, kind, cancellation.Token).ConfigureAwait(true);
            if (!IsMediaInsertionTarget(generation)) return;
            if (asset is null)
            {
                _generatedMediaStatus = LT("No file is ready yet. Check the LocalGPT Council and its approval inbox, then try again.");
                return;
            }

            var receipt = new PublisherMediaInsertionReceipt(asset.DeliveryId, _generatedMediaDocument, _generatedMediaPage,
                Guid.Empty, asset.ContentType, asset.Bytes.LongLength, asset.Sha256, asset.PeerChecksumVerified) { Graft = asset.Graft };
            var dataUrl = $"data:{asset.ContentType};base64,{Convert.ToBase64String(asset.Bytes)}";
            if (State.FindGeneratedMedia<PublicationElement>(receipt) is { } existing)
            {
                State.SelectElement(existing.Id);
            }
            else if (kind == "picture")
            {
                var module = await JS.InvokeAsync<IJSObjectReference>("import", cancellation.Token, "./js/pictureStudioInterop.js?v=5.3.3-svg1").ConfigureAwait(true);
                await using (module.ConfigureAwait(true))
                {
                    var size = await module.InvokeAsync<PictureImageSize>("getPictureImageSize", cancellation.Token, dataUrl).ConfigureAwait(true);
                    if (!IsMediaInsertionTarget(generation)) return;
                    if (size is not { Width: > 0, Height: > 0 }) throw new InvalidDataException("The generated picture could not be decoded.");
                    State.AddImage(dataUrl, asset.FileName, pixelWidth: size.Width, pixelHeight: size.Height, delivery: receipt with { ImageSize = size });
                }
            }
            else
            {
                var module = await JS.InvokeAsync<IJSObjectReference>("import", cancellation.Token, "./js/mediaStudioInterop.js?v=5.2.9").ConfigureAwait(true);
                await using (module.ConfigureAwait(true))
                {
                    var temporaryAssetId = Guid.NewGuid();
                    var inspectionUrl = MediaAssets.RegisterBytes(temporaryAssetId, asset.Bytes, asset.ContentType);
                    try
                    {
                        var info = await module.InvokeAsync<MediaSourceInfo>("inspectMediaDataUrl", cancellation.Token, inspectionUrl, kind).ConfigureAwait(true);
                        if (!IsMediaInsertionTarget(generation)) return;
                        if (!double.IsFinite(info.DurationSeconds) || info.DurationSeconds <= 0)
                            throw new InvalidDataException("The generated media has no readable playback duration.");
                        if (kind == "video" && info.ImageSize is not { Width: > 0, Height: > 0 })
                            throw new InvalidDataException("The generated video has no readable frame dimensions.");
                        receipt = receipt with { DurationSeconds = info.DurationSeconds, ImageSize = info.ImageSize };
                        PublicationMediaElement media;
                        if (kind == "audio")
                        {
                            media = State.AddAudio(dataUrl, asset.ContentType, asset.FileName, info.DurationSeconds, info.WaveformSamples, delivery: receipt);
                        }
                        else
                        {
                            media = State.AddVideo(dataUrl, asset.ContentType, asset.FileName, info.DurationSeconds, info.PosterDataUrl,
                                delivery: receipt, waveformSamples: info.WaveformSamples);
                        }
                        MediaAssets.Copy(temporaryAssetId, media.Id);
                        State.SelectElement(media.Id);
                        _timelineVisible = true;
                    }
                    finally
                    {
                        MediaAssets.Remove(temporaryAssetId);
                    }
                }
            }

            _pendingMedia.Remove((_generatedMediaPeer.ToUpperInvariant(), _generatedMediaDocument, _generatedMediaPage, kind));
            _generatedMediaRequest = Guid.Empty;
            await CloseMediaAiAsync().ConfigureAwait(true);
            ShowNotice($"{LT("Inserted generated media")} {asset.FileName}");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Logger.LogDebug("Canceled generated media insertion.");
        }
        catch (Exception error)
        {
            if (generation == _mediaAiGeneration && _mediaAiVisible)
            {
                _generatedMediaStatus = error.Message;
                Notifications.Error(error.Message, source: nameof(Editor));
            }
            Logger.LogWarning(error, "Could not insert LocalGPT-generated media of kind {Kind}.", kind);
        }
        finally
        {
            if (ReferenceEquals(_mediaAiCancellation, cancellation))
            {
                _mediaAiCancellation = null;
                _mediaAiBusy = false;
            }
            cancellation.Dispose();
        }
    }

    private bool IsMediaInsertionTarget(int generation)
    {
        try
        {
            return _mediaAiVisible && generation == _mediaAiGeneration &&
        State.Document.Id == _generatedMediaDocument && State.CurrentPage.Id == _generatedMediaPage &&
        string.Equals(LocalGptConnection.State.PeerId, _generatedMediaPeer, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Editor.IsMediaInsertionTarget failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

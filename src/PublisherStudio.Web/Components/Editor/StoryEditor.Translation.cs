using System.Globalization;
using System.Text.Json;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services.OrganicPlugins;

namespace PublisherStudio.Components.Editor;

/// <summary>Provides the Story Editor actions for translating selected text over 1-Wire.</summary>
public partial class StoryEditor
{
    private const string TranslationCapabilityKey = "localgpt.text.translate";
    private const int MaximumTranslationLength = 4000;
    private readonly JsonSerializerOptions _translationJson = new(JsonSerializerDefaults.Web);
    private StoryTranslationLanguage[] StoryTranslationLanguages = [];

    private string _translationText = string.Empty;
    private string? _translationSource;
    private string? _translationTarget;
    private bool _translationSubmitting;

    private bool CanTranslateStory => ShowAiCouncilActions && LocalGptConnection.State.HasCapability(TranslationCapabilityKey);
    private bool CanSendTranslation => CanTranslateStory && !_translationSubmitting && _translationText.Length > 0
        && _translationSource is not null && _translationTarget is not null && _translationSource != _translationTarget;

    private async Task AiTranslateSelection()
    {
        if (!CanTranslateStory || TextFrame is null)
            return;

        _aiStoryPanelVisible = true;
        _translationText = string.Empty;
        StoryTranslationLanguages = StoryLocalization.GetAvailableCultures()
            .Select(code => new StoryTranslationLanguage(code, CultureInfo.GetCultureInfo(code).NativeName))
            .OrderBy(language => language.Name, StringComparer.CurrentCulture)
            .ToArray();
        if (!StoryTranslationLanguages.Any(language => language.Code == _translationSource))
            _translationSource = null;
        if (!StoryTranslationLanguages.Any(language => language.Code == _translationTarget))
            _translationTarget = null;
        var story = TextFrame.Id;
        if (!HasSelectedStoryText)
        {
            _aiRequestStatus = "Select text in the story before translating.";
            return;
        }

        string selectedText;
        try
        {
            var span = await _selection.ActiveSubDocument.GetTextSpanAsync(_selection.Intervals[0]);
            selectedText = span.Text ?? string.Empty;
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Could not read the selected story text ({FailureType}).", exception.GetType().Name);
            if (Visible && TextFrame?.Id == story)
                OperationalNotifications.Warning("Select the story text again before translating.");
            return;
        }
        if (!Visible || TextFrame?.Id != story)
            return;
        if (string.IsNullOrWhiteSpace(selectedText) || selectedText.Length > MaximumTranslationLength)
        {
            _aiRequestStatus = $"Select between 1 and {MaximumTranslationLength:N0} characters to translate.";
            return;
        }

        _translationText = selectedText;
        _aiRequestStatus = string.Empty;
    }

    private async Task SendTranslationAsync()
    {
        if (!CanSendTranslation || TextFrame is null)
            return;

        var story = TextFrame.Id;
        var target = $"StoryEditor:{story}:{Guid.NewGuid():N}";
        _translationSubmitting = true;
        _aiRequestStatus = "Sending the translation request to LocalGPT…";
        try
        {
            var envelope = new OrganicWireEnvelope
            {
                MessageType = OrganicWireMessageType.Invoke,
                TargetPeerId = LocalGptConnection.State.PeerId,
                CapabilityKey = TranslationCapabilityKey,
                Controller = "OneWire",
                Method = "POST",
                Route = "/api/onewire/capabilities/" + TranslationCapabilityKey,
                Organs = ["brain"],
                Skills = ["translation"],
                UserConfirmed = true,
                RequiresHumanInteractionOnTargetSystem = true,
                Properties = new Dictionary<string, JsonElement>
                {
                    ["Parameters"] = JsonSerializer.SerializeToElement(new
                    {
                        text = _translationText,
                        sourceLanguage = _translationSource,
                        targetLanguage = _translationTarget
                    })
                }
            };
            envelope.NormalizeInteractionKind();
            var correlationId = await LocalGptConnection.SendEnvelopeAsync(envelope);
            if (Visible && TextFrame?.Id == story)
            {
                _translationText = string.Empty;
                _aiRequestStatus = "Waiting for LocalGPT to accept the translation request…";
            }
            TaskRunner.Run(nameof(StoryEditor), nameof(ObserveTranslationAsync),
                cancellation => ObserveTranslationAsync(correlationId, target, cancellation));
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Could not submit a story translation ({FailureType}).", exception.GetType().Name);
            if (Visible && TextFrame?.Id == story)
                _aiRequestStatus = "Could not send the translation request. Check the LocalGPT connection and try again.";
        }
        finally
        {
            _translationSubmitting = false;
        }
    }

    private async Task ObserveTranslationAsync(Guid correlationId, string target, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
        string status;
        try
        {
            while (true)
            {
                var remaining = deadline - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    throw new TimeoutException();
                var response = await LocalGptConnection.WaitForResultAsync(correlationId, remaining, cancellationToken);
                if (response.MessageType == OrganicWireMessageType.ApprovalRequired)
                {
                    await UpdateTranslationStatusAsync(target, "Approve the translation request in LocalGPT. PublisherStudio will keep waiting.");
                    continue;
                }
                if (response.MessageType == OrganicWireMessageType.Error)
                {
                    status = string.IsNullOrWhiteSpace(response.Error) ? "LocalGPT rejected the translation request." : response.Error;
                    break;
                }
                if (response.MessageType != OrganicWireMessageType.WorkResult)
                    continue;
                if (response.Properties is null || !response.Properties.TryGetValue("Status", out var state)
                    || state.ValueKind != JsonValueKind.String || state.GetString() != "Completed")
                {
                    status = string.IsNullOrWhiteSpace(response.Error) ? "LocalGPT did not complete the translation." : response.Error;
                    break;
                }
                if (!response.Properties.TryGetValue("ResultJson", out var resultJson)
                    || resultJson.ValueKind != JsonValueKind.String
                    || JsonSerializer.Deserialize<StoryTranslationResult>(resultJson.GetString() ?? "{}", _translationJson) is not { } result
                    || string.IsNullOrWhiteSpace(result.Text))
                {
                    status = "LocalGPT completed the request without returning translated text.";
                    break;
                }

                OrganicResults.AddTextProposal(new OrganicTextInsertionProposal
                {
                    Target = target,
                    Text = result.Text,
                    Reason = $"Translation by {result.ModelName} ({result.Provider})"
                });
                status = "The translation is ready for review.";
                break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (TimeoutException)
        {
            status = "The translation request timed out. Check its status in LocalGPT before trying again.";
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Story translation {CorrelationId} failed ({FailureType}).", correlationId, exception.GetType().Name);
            status = "Could not read the translation result. Check the 1-Wire request in LocalGPT.";
        }

        await UpdateTranslationStatusAsync(target, status);
    }

    private Task UpdateTranslationStatusAsync(string target, string status)
    {
        try
        {
            return InvokeAsync(() =>
    {
        if (Visible && TextFrame is { } story && target.StartsWith($"StoryEditor:{story.Id}:", StringComparison.Ordinal))
        {
            _aiRequestStatus = status;
            StateHasChanged();
        }
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("StoryEditor.UpdateTranslationStatusAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record StoryTranslationLanguage(string Code, string Name);
    private sealed record StoryTranslationResult(string Text, string ModelName, string Provider);
}

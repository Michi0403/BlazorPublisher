using System.Text.Json;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Starts a verified workbook Council request for a selected live PublisherStudio editor.</summary>
public sealed class PublisherWorkbookCouncilRequestService(
    ILocalGptConnectionService connection,
    IPublisherEditorSessionRegistry sessions,
    IOrganicPermissionStore permissions,
    IOptions<OrganicPluginOptions> options,
    ILogger<PublisherWorkbookCouncilRequestService> logger)
{
    private const string VerifiedWorkbookMarker = "localgpt.council.verified-typed-workbook";
    private const string DeliveryBoundary = "VerifiedTypedWorkbook";

    internal bool IsAvailable(IReadOnlyList<OrganicCapabilityDescriptor> localCapabilities)
    {
        try
        {
            return connection.State.IsConnected && connection.State.IsLinked &&
                localCapabilities.Any(item => item.IsEnabled && item.IsOnline && item.AllowPeerInvocation &&
                    string.Equals(item.Key, OrganicDocumentCreationStore.Capability, StringComparison.OrdinalIgnoreCase) &&
                    permissions.IsCapabilityExposed(connection.State.PeerId, item)) &&
                connection.State.RemoteCapabilities.Any(item => item.IsEnabled && item.IsOnline &&
                    string.Equals(item.Key, "council.run", StringComparison.OrdinalIgnoreCase) &&
                    item.UiActivationKeys.Contains(VerifiedWorkbookMarker, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not check the verified workbook capability.");
            throw;
        }
    }

    internal string ResolveTeamKey(string selection)
    {
        try
        {
            var advertised = connection.State.RemoteCapabilities
                .Where(item => item.IsEnabled && item.IsOnline &&
                    string.Equals(item.Key, "council.run", StringComparison.OrdinalIgnoreCase) &&
                    item.UiActivationKeys.Contains(VerifiedWorkbookMarker, StringComparer.OrdinalIgnoreCase))
                .SelectMany(item => item.Skills).ToArray();
            var automatic = string.IsNullOrWhiteSpace(selection) || string.Equals(selection, "auto", StringComparison.OrdinalIgnoreCase);
            var requested = automatic ? "spreadsheet-team" : selection;
            var match = advertised.FirstOrDefault(key => string.Equals(key, requested, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
            if (!automatic)
                throw new InvalidOperationException("The selected team is unavailable on the linked LocalGPT. Choose an advertised team or Auto.");

            return advertised.FirstOrDefault(key => string.Equals(key, "general", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The linked LocalGPT advertises neither Spreadsheet Team nor General Council. Choose an available team.");
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not resolve a team for verified workbook delivery ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    internal async Task<Guid> SubmitAsync(OrganicCouncilPromptRequest request, PublisherEditorSessionSnapshot target,
        string userPrompt, string userTitle, IReadOnlyList<OrganicCapabilityDescriptor> localCapabilities)
    {
        try
        {
            if (!IsAvailable(localCapabilities))
                throw new InvalidOperationException("Connect a LocalGPT version that advertises verified workbook delivery.");
            var current = (await sessions.GetSessionsAsync().ConfigureAwait(false)).SingleOrDefault(session => session.Id == target.Id);
            if (current is null || current.PublicationId != target.PublicationId || current.CurrentPage != target.CurrentPage ||
                target.CurrentPage < 1 || target.CurrentPage > current.PageCount)
                throw new InvalidOperationException("The selected editor or page changed. Refresh the open editors and select the target again.");

            request.TeamKey = ResolveTeamKey(request.TeamKey);
            var publisherPeerId = $"publisherstudio:{Environment.MachineName}";
            request.RequestedOrganicCapabilities = [OrganicDocumentCreationStore.Capability];
            var limits = options.Value.DocumentCreation;
            request.MaxContextTokens = Math.Clamp(limits.VerifiedWorkbookCouncilMaxContextTokens, 1024, 262144);
            request.MaxOutputTokens = Math.Clamp(limits.VerifiedWorkbookCouncilMaxOutputTokens, 256, request.MaxContextTokens);
            request.ExternalProjectContextJson = JsonSerializer.Serialize(new
            {
                Source = "PublisherStudio",
                WorkbookDeliveryBoundary = DeliveryBoundary,
                SessionId = target.Id,
                Page = target.CurrentPage,
                PublisherPeerId = publisherPeerId,
                WorkbookTitle = userTitle.Trim()
            });
            request.Prompt = $$"""
                User request:
                {{userPrompt.Trim()}}

                Create exactly one verified native Excel workbook. Use the user's facts and calculations. The requested title is {{JsonSerializer.Serialize(userTitle.Trim())}}; choose a concise title if this is empty.
                Use the registered Council tool organic.plugin.invoke with peerId {{JsonSerializer.Serialize(publisherPeerId)}}, capabilityKey "publisher.document.create", and a payload containing kind "spreadsheet", title, sessionId "{{target.Id:D}}", page {{target.CurrentPage}}, and workbook { "sheetName": "…", "rows": […] }. The workbook rows contain text, numbers, booleans, null, or a same-sheet numeric sum object such as { "sum": "B2:B3" }.
                Omit content. Submit one worksheet creation only and wait for its ordinary approvals and verified result. Do not send a text proposal or CSV fallback.
                If native function dispatch is unavailable, the final answer must be a single JSON object with exactly sheetName and rows. LocalGPT will validate and request approval for delivery to the same editor.
                """;
            return await connection.SendCouncilRequestAsync(request).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not submit the verified workbook Council request ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }
}

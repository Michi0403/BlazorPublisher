using System.Text.Json;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using PublisherStudio.Services.OrganicPlugins;

internal static partial class TrainedWireDelivery
{
    // The existing native Story fixture has already made its own approval decision in this private profile.
    private static async Task VerifyStoryStatusAsync(IServiceProvider services, Exchange exchange,
        IOrganicRuntimeSecurityService security, string localPeer, CancellationToken token)
    {
        var codec = services.GetRequiredService<IOrganicPluginProtocolCodec>();
        var frame = await exchange.ReceiveAsync("status.request");
        var request = codec.DeserializeAndValidate(frame);
        Check(request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && request.Properties is null,
            "Expected a protected status request.");
        await security.UnprotectIncomingAsync(request, token);
        Check(request.SourcePeerId == "localgpt" && request.TargetPeerId == localPeer && !request.UserConfirmed &&
            request.MessageType == OneWireMessageType.WorkStatusRequest && request.Properties is { Count: 2 } &&
            request.CapabilityKey == OrganicDocumentCreationStore.Capability, "Unexpected status query.");
        var message = request.Properties!["OriginalRequestMessageId"].GetGuid();
        var session = request.Properties["RequestedSessionId"].GetGuid();
        Check(message == request.CorrelationId && message != Guid.Empty && session != Guid.Empty, "Wrong status identity.");
        var store = services.GetRequiredService<OrganicDocumentCreationStore>();
        var transfers = services.GetRequiredService<OrganicFileTransferStore>();
        Task<Dictionary<string, JsonElement>?> Read(string peer, Guid id, Guid correlation, Guid owner, bool authenticated) =>
            store.GetStatusPropertiesAsync(peer, id, correlation, owner, authenticated, transfers, codec.JsonOptions, token);
        Check(await Read("other-fixture", message, message, session, true) is null &&
            await Read("localgpt", Guid.NewGuid(), message, session, true) is null &&
            await Read("localgpt", message, Guid.NewGuid(), session, true) is null &&
            await Read("localgpt", message, message, Guid.NewGuid(), true) is null &&
            await Read("localgpt", message, message, session, false) is null, "A foreign query returned a Story.");
        var status = await Read(request.SourcePeerId, message, request.CorrelationId, session,
            request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned);
        Check(status is { Count: 1 } && status[OrganicDocumentCreationStore.ReceiptProperty].GetProperty("Transcript").ValueKind
            == JsonValueKind.Object, "Missing saved transcript receipt.");
        var reply = new OneWireEnvelope
        {
            MessageType = OneWireMessageType.WorkResult, ReplyToMessageId = message, CorrelationId = request.CorrelationId,
            SourcePeerId = localPeer, TargetPeerId = request.SourcePeerId,
            CapabilityKey = request.CapabilityKey, Properties = status
        };
        await security.ProtectOutgoingAsync(reply, token);
        Check(reply.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && reply.Properties is null, "Unprotected status.");
        await exchange.SendAsync("status.reply", codec.Serialize(reply));
    }
}

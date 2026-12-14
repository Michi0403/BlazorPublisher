using System.Reflection;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.Configuration;
using PublisherStudio.Services.OrganicPlugins;

internal static partial class TrainedWireDelivery
{
    // Use a real editor session and the workbook form's request builder. Only the capability list
    // and transport are fixtures. The isolated peer receives the sealed frame via a private file.
    private static async Task SendWorkbookOrderAsync(IServiceProvider services, Exchange exchange,
        IOrganicRuntimeSecurityService security, string localPeer, CancellationToken token)
    {
        var registry = services.GetRequiredService<IPublisherEditorSessionRegistry>();
        var insertion = services.GetRequiredService<PublisherAiDocumentInsertionService>();
        var session = registry.Register(id => Task.FromResult(insertion.DescribeSession(id)),
            _ => throw new InvalidOperationException("Unexpected insertion."),
            _ => throw new InvalidOperationException("Unexpected export."));
        var connection = DispatchProxy.Create<ILocalGptConnectionService, TypedWorkbookDelivery.CapturingCouncilConnection>();
        var capture = (TypedWorkbookDelivery.CapturingCouncilConnection)connection;
        capture.State.PeerId = "localgpt";
        capture.State.RemoteCapabilities.Add(new OneWireCapabilityDescriptor
        {
            Key = "council.run", IsEnabled = true, IsOnline = true, Skills = ["spreadsheet-team"],
            UiActivationKeys = ["localgpt.council.verified-typed-workbook", "localgpt.council.exact-workbook-sheet-v1",
                "localgpt.council.workbook-balances-v1"]
        });
        var editor = new PublisherWorkbookCouncilRequestService(connection, registry,
            services.GetRequiredService<IOrganicPermissionStore>(), services.GetRequiredService<IOptions<OrganicPluginOptions>>(),
            services.GetRequiredService<IFileLocalizationService>(), NullLogger<PublisherWorkbookCouncilRequestService>.Instance);
        var capabilities = await services.GetRequiredService<IOrganicCapabilityCatalog>().GetCapabilitiesAsync();
        var factory = services.GetRequiredService<IOrganicWireEnvelopeFactory>();
        var codec = services.GetRequiredService<IOrganicPluginProtocolCodec>();
        var correlations = new HashSet<Guid>();

        async Task SendAsync(string file, string instruction)
        {
            var request = new OneWireCouncilRequest { TeamKey = "auto", IncludeMemory = false, SaveToMemory = false };
            await editor.SubmitAsync(request, insertion.DescribeSession(session), instruction,
                "Order control", capabilities, "Inventory & costs", "Acorn North|16|5|3\nChipmunk|9|0|7");
            var envelope = factory.CreateCouncilEnvelope(request, localPeer, capture.State.PeerId);
            Check(envelope.CorrelationId != Guid.Empty && correlations.Add(envelope.CorrelationId) &&
                capture.SendCount == correlations.Count && capture.Request == request, "Expected independent workbook requests.");
            // No operator is present. The receiver captures the Goal without invoking a Council.
            envelope.UserConfirmed = false;
            await security.ProtectOutgoingAsync(envelope, token);
            Check(envelope.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && envelope.Properties is null,
                "Unprotected editor request.");
            await exchange.SendAsync(file, codec.Serialize(envelope));
        }

        await SendAsync("workbook.request", """Keep exactly this order ["Chipmunk","Acorn North"]. Ask if the orders conflict.""");
        await SendAsync("review.request", """Keep exactly this order ["Acorn North","Chipmunk"].""");
    }
}

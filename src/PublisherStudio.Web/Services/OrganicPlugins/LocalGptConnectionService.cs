using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>
/// Coordinates LocalGPT connection behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
/// <param name="discovery">Local gpt discovery registry dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="httpClients">HTTP client factory used to read the LocalGPT 1-Wire profile when the user enters an application URL.</param>
/// <param name="codec">Organic plugin protocol codec dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="security">Organic runtime security service dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="capabilities">Organic capability catalog dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="permissions">Organic permission store dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="work">Organic work coordinator dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="results">Organic result store dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="storyProposals">Owns the native StoryEditor receipts available to their authenticated requesters.</param>
/// <param name="documentCreations">Owns document creation receipts available to their authenticated requesters.</param>
/// <param name="fileTransfers">Re-offers verified workbook bytes from saved receipts over the usual file transfer.</param>
/// <param name="replayGuard">Organic replay guard dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="transportSecurityPolicy">Organic transport security policy dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="runtimeState">Organic connection runtime state dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="envelopeFactory">Organic wire envelope factory dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="runtimeEndpointState">Runtime endpoint state dependency used by the LocalGPT connection workflow to provide the corresponding application capability.</param>
/// <param name="traffic">1-Wire traffic journal that logs and shows every packet this connection sends or receives.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class LocalGptConnectionService(
    ILocalGptDiscoveryRegistry discovery,
    IHttpClientFactory httpClients,
    IOrganicPluginProtocolCodec codec,
    IOrganicRuntimeSecurityService security,
    IOrganicCapabilityCatalog capabilities,
    IOrganicPermissionStore permissions,
    IOrganicWorkCoordinator work,
    IOrganicResultStore results,
    OrganicStoryProposalStore storyProposals,
    OrganicDocumentCreationStore documentCreations,
    OrganicFileTransferStore fileTransfers,
    IOrganicReplayGuard replayGuard,
    IOrganicTransportSecurityPolicy transportSecurityPolicy,
    IOrganicConnectionRuntimeState runtimeState,
    IOrganicWireEnvelopeFactory envelopeFactory,
    IRuntimeEndpointState runtimeEndpointState,
    IOrganicWireTrafficJournal traffic,
    ILogger<LocalGptConnectionService> logger) : ILocalGptConnectionService
{
    private const string PairingRequiredMessage = "Open 1-Wire security and trust in PublisherStudio and choose Create identity. Exchange pairing tickets with LocalGPT, then reconnect.";
    private const string RenewTrustMessage = "The saved 1-Wire trust has expired. Open 1-Wire security and trust, choose Renew trust for LocalGPT, then reconnect. Renew in LocalGPT too if its approval expired.";
    private Guid pendingCapabilityRequestId;

    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to lifecycle gate state owned by <see cref="LocalGptConnectionService"/>.
    /// </summary>
    private readonly SemaphoreSlim lifecycleGate = new(1, 1);
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to write gate state owned by <see cref="LocalGptConnectionService"/>.
    /// </summary>
    private readonly SemaphoreSlim writeGate = new(1, 1);
    /// <summary>Coalesces capability-catalog and permission changes for the live 1-Wire directory synchronization loop.</summary>
    private readonly SemaphoreSlim capabilitySynchronizationSignal = new(0, 1);
    /// <summary>
    /// Stores the in-memory active invocations collection maintained internally by <see cref="LocalGptConnectionService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, Task> activeInvocations = new();
    /// <summary>
    /// Stores the in-memory response waiters collection maintained internally by <see cref="LocalGptConnectionService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<OrganicWireEnvelope>> responseWaiters = new();
    /// <summary>
    /// Stores the in-memory recent responses collection maintained internally by <see cref="LocalGptConnectionService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, OrganicWireEnvelope> recentResponses = new();
    /// <summary>
    /// Stores the TCP client dependency used by <see cref="LocalGptConnectionService"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private TcpClient? client;
    /// <summary>
    /// Stores the internal reader state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private StreamReader? reader;
    /// <summary>
    /// Stores the internal writer state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private StreamWriter? writer;
    /// <summary>
    /// Stores the cancellation source used by <see cref="LocalGptConnectionService"/> to stop its current background or asynchronous operation.
    /// </summary>
    private CancellationTokenSource? connectionCancellation;
    /// <summary>
    /// Stores the internal read loop state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private Task? readLoop;
    /// <summary>
    /// Stores the internal capability synchronization loop state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private Task? capabilitySynchronizationLoop;
    /// <summary>
    /// Stores the internal last advertised capability fingerprint state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private string lastAdvertisedCapabilityFingerprint = string.Empty;
    /// <summary>
    /// Stores the internal peer identifier state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private string peerId = string.Empty;
    /// <summary>
    /// Stores the internal connection identifier state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private Guid connectionId;
    /// <summary>
    /// Stores the internal local peer identifier state used by <see cref="LocalGptConnectionService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly string localPeerId = $"publisherstudio:{Environment.MachineName}";
    /// <summary>
    /// Stores the remote TCP endpoint of the current connection, captured once at connect so the traffic journal never touches a closing socket.
    /// </summary>
    private string remoteEndpoint = string.Empty;

    /// <summary>
    /// Occurs when changed changes or completes in <see cref="LocalGptConnectionService"/>, allowing interested callers to react without polling internal state.
    /// </summary>
    public event Action? Changed;
    /// <summary>
    /// Gets the state value that forms part of the LocalGPT connection state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The state value exposed by <see cref="LocalGptConnectionService"/>.</value>
    public OrganicConnectionState State { get; } = new();

    /// <summary>
    /// Resolve a user-selected LocalGPT HTTP/HTTPS profile without relying on UDP discovery.
    /// HTTPS certificates must pass the operating system trust check. The profile does not establish
    /// MFA trust: the established 1-Wire transport still performs its normal reciprocal handshake.
    /// </summary>
    public async Task<OrganicConnectionState> ConnectByWebUrlAsync(string applicationBaseUrl, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Uri.TryCreate(applicationBaseUrl?.Trim(), UriKind.Absolute, out var baseUri)
                || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps)
                || !string.IsNullOrEmpty(baseUri.UserInfo)
                || !string.IsNullOrEmpty(baseUri.Query)
                || !string.IsNullOrEmpty(baseUri.Fragment)
                || (baseUri.AbsolutePath != "/" && !string.IsNullOrEmpty(baseUri.AbsolutePath)))
                throw new ArgumentException("Enter a LocalGPT application origin such as http://host:port or https://host:port, without credentials or paths.", nameof(applicationBaseUrl));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var client = httpClients.CreateClient();
            var profileUrl = new Uri(baseUri, "/api/onewire/http-json/profile");
            var profileEndpoint = baseUri.GetLeftPart(UriPartial.Authority);
            JournalProfile(OrganicWireTrafficDirections.Sent, profileEndpoint, $"GET {profileUrl.AbsolutePath}", null);
            using var response = await client.GetAsync(profileUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var profileBody = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            JournalProfile(
                OrganicWireTrafficDirections.Received,
                profileEndpoint,
                profileBody,
                response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is { } effectiveUri &&
                (!string.Equals(effectiveUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(effectiveUri.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
                 effectiveUri.Port != baseUri.Port))
                throw new InvalidDataException("The profile request was redirected to a different application origin. Enter the redirected HTTPS/HTTP origin explicitly.");
            // The body was read once for the traffic journal; parse that same text instead of reading the stream twice.
            var profile = JsonSerializer.Deserialize<LocalGptWebConnectionProfile>(profileBody, codec.JsonOptions)
                ?? throw new InvalidDataException("LocalGPT returned an empty 1-Wire profile.");
            var advertisement = profile.Peer ?? throw new InvalidDataException("LocalGPT did not advertise its 1-Wire identity.");
            if (!string.Equals(advertisement.Application, "LocalGPT", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(advertisement.PeerId))
                throw new InvalidDataException("The supplied application URL did not return a LocalGPT peer identity.");
            var tcpPort = advertisement.ServicePort > 0 ? advertisement.ServicePort : profile.Settings?.ServicePort ?? 0;
            if (tcpPort is < 1 or > 65535)
                throw new InvalidDataException("LocalGPT did not advertise a usable 1-Wire TCP service port. Enable the 1-Wire transport in LocalGPT.");

            // Always connect to the origin the user explicitly selected, never to an arbitrary address
            // embedded inside a response. Both HTTP and HTTPS can resolve the same trusted peer.
            advertisement.Address = baseUri.Host;
            advertisement.HostName = baseUri.Host;
            advertisement.ServicePort = tcpPort;
            advertisement.WebBaseUrl = baseUri.GetLeftPart(UriPartial.Authority);
            advertisement.SeenUtc = DateTimeOffset.UtcNow;
            discovery.Upsert(advertisement);
            logger.LogInformation("Resolved LocalGPT identity {PeerId} via {Scheme} application endpoint. Opening the normal authenticated 1-Wire transport.", advertisement.PeerId, baseUri.Scheme);
            return await ConnectAsync(advertisement.PeerId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Resolving the selected LocalGPT application origin or opening its authenticated 1-Wire transport failed.");
            throw;
        }
    }

    public sealed class LocalGptWebConnectionProfile
    {
        public OrganicPeerAdvertisement? Peer { get; set; }
        public LocalGptWebConnectionSettings? Settings { get; set; }
    }

    public sealed class LocalGptWebConnectionSettings
    {
        public int ServicePort { get; set; }
    }

    /// <summary>
    /// Performs connect as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="requestedPeerId">Identifier of the requested peer to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The organic connection state produced by the operation.</returns>
    public async Task<OrganicConnectionState> ConnectAsync(string requestedPeerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedPeerId);
        await lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await DisconnectCoreAsync().ConfigureAwait(false);
            var peer = discovery.GetPeer(requestedPeerId) ?? throw new KeyNotFoundException("The selected LocalGPT discovery entry is no longer available.");
            var localSecurity = await security.GetPublicDescriptorAsync(cancellationToken).ConfigureAwait(false);
            var peerHasIdentity = peer.Security?.HasRuntimeSecret == true;
            if (peerHasIdentity && !localSecurity.HasRuntimeSecret)
            {
                State.LastError = PairingRequiredMessage;
                Changed?.Invoke();
                return State;
            }

            if (peerHasIdentity)
            {
                var now = DateTimeOffset.UtcNow;
                var savedPeers = await security.GetTrustedPeersAsync(cancellationToken).ConfigureAwait(false);
                if (savedPeers.Any(saved => string.Equals(saved.PeerId, requestedPeerId, StringComparison.OrdinalIgnoreCase) &&
                    (saved.ValidUntilUtc <= now || saved.MfaVerifiedUntilUtc <= now)))
                {
                    State.LastError = RenewTrustMessage;
                    Changed?.Invoke();
                    return State;
                }
            }

            capabilities.Changed += SignalCapabilitySynchronization;
            permissions.Changed += SignalCapabilitySynchronization;
            var address = NormalizeAddress(peer.Address, peer.HostName);
            var tcp = new TcpClient();
            await tcp.ConnectAsync(address, peer.ServicePort, cancellationToken).ConfigureAwait(false);
            var remoteAddress = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
            remoteEndpoint = (tcp.Client.RemoteEndPoint as IPEndPoint)?.ToString() ?? string.Empty;
            var isLoopback = remoteAddress is not null && IPAddress.IsLoopback(remoteAddress);
            var stream = tcp.GetStream();
            var connectedReader = new StreamReader(stream, Encoding.UTF8, false, 8192, leaveOpen: true);
            var connectedWriter = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true };
            var connectedId = Guid.NewGuid();
            client = tcp;
            reader = connectedReader;
            writer = connectedWriter;
            connectionCancellation = new CancellationTokenSource();
            connectionId = connectedId;
            runtimeState.SetConnected(connectedId, requestedPeerId, isLoopback);
            peerId = requestedPeerId;
            State.IsConnected = true;
            State.IsLinked = false;
            State.PeerId = requestedPeerId;
            State.DisplayName = peer.DisplayName;
            State.ConnectedUtc = DateTimeOffset.UtcNow;
            State.LastError = string.Empty;
            discovery.SetConnected(requestedPeerId, true);
            readLoop = ReadLoopAsync(connectedId, requestedPeerId, connectedReader, connectedWriter, isLoopback, localSecurity.HasRuntimeSecret, peerHasIdentity, connectionCancellation.Token);
            Changed?.Invoke();

            var localDirectory = await BuildLocalCapabilityDirectoryAsync(requestedPeerId, cancellationToken).ConfigureAwait(false);
            var localCapabilities = localDirectory.Capabilities;
            var localSkills = localDirectory.Skills;
            var localUiFeatures = localDirectory.UiFeatures;
            var localHardware = localDirectory.Hardware;
            var hello = new OrganicWireEnvelope
            {
                MessageType = OrganicWireMessageType.Hello,
                CorrelationId = connectedId,
                SourcePeerId = localPeerId,
                TargetPeerId = requestedPeerId,
                Properties = new Dictionary<string, JsonElement>
                {
                    ["Peer"] = JsonSerializer.SerializeToElement(new OrganicPeerAdvertisement
                    {
                        PeerId = localPeerId,
                        DisplayName = "PublisherStudio / BlazorPublisher",
                        Application = "PublisherStudio",
                        ApplicationVersion = typeof(LocalGptConnectionService).Assembly.GetName().Version?.ToString(3) ?? string.Empty,
                        HostName = Environment.MachineName,
                        Address = "0.0.0.0",
                        ServicePort = 0,
                        DiscoveryPort = OrganicWireProtocol.DefaultDiscoveryPort,
                        WebBaseUrl = runtimeEndpointState.BaseUrl,
                        IsConnected = true,
                        TransportKind = OneWireTransportKind.Tcp,
                        SupportedTransports = ["tcp", "http-json"],
                        Security = localSecurity,
                        Capabilities = localCapabilities.ToList(),
                        Skills = localSkills.ToList(),
                        UiFeatures = localUiFeatures.ToList(),
                        Hardware = localHardware.ToList()
                    }, codec.JsonOptions)
                }
            };
            await SendEnvelopeAsync(hello, cancellationToken).ConfigureAwait(false);
            lastAdvertisedCapabilityFingerprint = localDirectory.Fingerprint;
            capabilitySynchronizationLoop = SynchronizeLocalCapabilityDirectoryAsync(
                connectedId,
                requestedPeerId,
                connectedWriter,
                isLoopback,
                connectionCancellation.Token);
            logger.LogInformation("Connected PublisherStudio organic plugin to LocalGPT peer {PeerId} at {Address}:{Port}.", requestedPeerId, address, peer.ServicePort);
            return State;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            State.IsConnected = false;
            State.LastError = string.Empty;
            Changed?.Invoke();
            await DisconnectCoreAsync().ConfigureAwait(false);
            return State;
        }
        catch (Exception ex) when (ex is SocketException or IOException or InvalidOperationException or KeyNotFoundException)
        {
            await DisconnectCoreAsync().ConfigureAwait(false);
            State.LastError = ex.Message;
            Changed?.Invoke();
            logger.LogError(ex, "Could not connect PublisherStudio to LocalGPT peer {PeerId}.", requestedPeerId);
            return State;
        }
        finally { lifecycleGate.Release(); }
    }

    /// <summary>
    /// Performs disconnect as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task DisconnectAsync()
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.DisconnectAsync.");
                    await lifecycleGate.WaitAsync().ConfigureAwait(false);
                    try { await DisconnectCoreAsync().ConfigureAwait(false); }
                    finally { lifecycleGate.Release(); }
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.DisconnectAsync failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Performs send council request as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The GUID produced by the operation.</returns>
    public async Task<Guid> SendCouncilRequestAsync(OrganicCouncilPromptRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.SendCouncilRequestAsync.");
                    var envelope = envelopeFactory.CreateCouncilEnvelope(request, localPeerId, peerId);
                    return await SendEnvelopeAsync(envelope, cancellationToken).ConfigureAwait(false);
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.SendCouncilRequestAsync failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Performs send envelope as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The GUID produced by the operation.</returns>
    public Task<Guid> SendEnvelopeAsync(OrganicWireEnvelope envelope, CancellationToken cancellationToken = default)
    {
        try
        {
            return SendConnectedEnvelopeAsync(envelope, requireProtection: false, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The connected 1-Wire send failed.");
            throw;
        }
    }

    private Task<Guid> SendConnectedEnvelopeAsync(OrganicWireEnvelope envelope, bool requireProtection, CancellationToken cancellationToken)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.SendEnvelopeAsync.");
                    ArgumentNullException.ThrowIfNull(envelope);
                    var connectedWriter = writer;
                    if (connectedWriter is null || !State.IsConnected) throw new InvalidOperationException("PublisherStudio is not connected to LocalGPT.");
                    if (!State.IsLinked && envelope.MessageType != OrganicWireMessageType.Hello)
                        throw new InvalidOperationException("The 1-Wire transport is waiting for LocalGPT frontend link approval.");
                    return SendEnvelopeCoreAsync(envelope, connectedWriter, peerId, runtimeState.GetSnapshot().IsLoopback, cancellationToken, requireProtection);
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.SendEnvelopeAsync failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Performs wait for result as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="timeout">Timeout value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The organic wire envelope produced by the operation.</returns>
    public async Task<OrganicWireEnvelope> WaitForResultAsync(Guid correlationId, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.WaitForResultAsync.");
            if (correlationId == Guid.Empty)
                throw new ArgumentException("A correlation id is required.", nameof(correlationId));
            if (recentResponses.TryRemove(correlationId, out var cached))
                return cached;

            var waiter = responseWaiters.GetOrAdd(
                correlationId,
                _ => new TaskCompletionSource<OrganicWireEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously));
            if (recentResponses.TryRemove(correlationId, out cached))
            {
                responseWaiters.TryRemove(correlationId, out _);
                return cached;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);
            try
            {
                return await waiter.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"No 1-Wire response for correlation {correlationId} arrived within {timeout.TotalSeconds:0.#} seconds.",
                    exception);
            }
            finally
            {
                responseWaiters.TryRemove(correlationId, out _);
            }
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, $"LocalGptConnectionService.WaitForResultAsync was canceled by its caller.");
            throw;
        }
        catch (TimeoutException exception)
        {
            logger.LogWarning(exception, $"LocalGptConnectionService.WaitForResultAsync timed out.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.WaitForResultAsync failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Performs send work result as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="item">Item value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task SendWorkResultAsync(OrganicPluginWorkItem item, CancellationToken cancellationToken = default)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.SendWorkResultAsync.");
                    ArgumentNullException.ThrowIfNull(item);
                    var requireProtection = item.Status == OrganicWorkStatus.Completed && documentCreations.RequiresProtectedDocumentRequest(item.Request);
                    await SendConnectedEnvelopeAsync(envelopeFactory.CreateWorkEnvelope(item, localPeerId), requireProtection, cancellationToken).ConfigureAwait(false);
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.SendWorkResultAsync failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Reads loop as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="connectedId">Identifier of the connected to use for this operation.</param>
    /// <param name="connectedPeerId">Identifier of the connected peer to use for this operation.</param>
    /// <param name="connectedReader">Connected reader value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="hasRuntimeIdentity">Whether PublisherStudio had a local runtime identity when it connected.</param>
    /// <param name="peerHasIdentity">Whether LocalGPT advertised a runtime identity.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ReadLoopAsync(Guid connectedId, string connectedPeerId, StreamReader connectedReader, StreamWriter connectedWriter, bool isLoopback, bool hasRuntimeIdentity, bool peerHasIdentity, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await connectedReader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                OrganicWireEnvelope? envelope = null;
                try
                {
                    envelope = codec.DeserializeAndValidate(line);
                    var isProtected = transportSecurityPolicy.IsProtected(envelope);
                    if (!hasRuntimeIdentity && isProtected)
                        throw new CryptographicException(PairingRequiredMessage);
                    await security.UnprotectIncomingAsync(envelope, cancellationToken).ConfigureAwait(false);
                    if (!string.Equals(envelope.SourcePeerId, connectedPeerId, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The organic 1-Wire SourcePeerId does not match the peer identity owned by this connection.");
                    if (string.Equals(envelope.SourcePeerId, localPeerId, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("A remote connection cannot claim PublisherStudio's local peer identity.");
                    if (peerHasIdentity && envelope.MessageType == OrganicWireMessageType.CapabilityResponse &&
                        envelope.CorrelationId == connectedId && !isProtected)
                        throw new CryptographicException("LocalGPT did not secure its 1-Wire capability reply. Verify reciprocal trust in both applications and reconnect.");
                    if (!isLoopback && transportSecurityPolicy.RequiresProtectedTransport(envelope.MessageType) && !isProtected)
                        throw new CryptographicException("A non-loopback organic 1-Wire connection requires MFA-verified message protection before application data can be received.");
                    if (!replayGuard.TryAccept(connectedPeerId, envelope.MessageId, envelope.CreatedUtc))
                        throw new InvalidDataException("This organic 1-Wire message id has already been processed or is outside the accepted replay window.");
                }
                catch (Exception rejection) when (rejection is not OperationCanceledException)
                {
                    // A rejected packet is journaled with its raw line before the read loop stops on it.
                    JournalTcp(OrganicWireTrafficDirections.Received, connectedPeerId, line, envelope, string.Empty, rejection.Message);
                    throw;
                }

                var accepted = envelope ?? throw new InvalidDataException("The organic 1-Wire frame produced no envelope.");
                JournalTcp(OrganicWireTrafficDirections.Received, connectedPeerId, line, accepted, string.Empty, null);
                await HandleIncomingAsync(accepted, connectedId, connectedPeerId, connectedWriter, isLoopback, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or SocketException or JsonException or InvalidDataException or ObjectDisposedException or CryptographicException)
        {
            if (connectionId == connectedId)
                State.LastError = ex.Message;
            logger.LogWarning(ex, $"PublisherStudio LocalGPT 1-Wire read loop stopped for peer {connectedPeerId}.");
        }
        finally
        {
            if (connectionId == connectedId)
            {
                State.IsConnected = false;
                State.IsLinked = false;
                State.IsLinkApprovalPending = false;
                State.LinkApprovalRequestId = null;
                discovery.SetConnected(connectedPeerId, false);
                Changed?.Invoke();
            }
        }
    }

    /// <summary>
    /// Handles incoming as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="connectedId">Identifier of the connected to use for this operation.</param>
    /// <param name="connectedPeerId">Identifier of the connected peer to use for this operation.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task HandleIncomingAsync(OrganicWireEnvelope envelope, Guid connectedId, string connectedPeerId, StreamWriter connectedWriter, bool isLoopback, CancellationToken cancellationToken)
    {
        try
        {
            if (envelope.MessageType is OrganicWireMessageType.WorkResult
                or OrganicWireMessageType.Error
                or OrganicWireMessageType.ApprovalRequired
                or OrganicWireMessageType.CapabilityResponse
                or OrganicWireMessageType.SkillResponse
                or OrganicWireMessageType.SkillStateUpdate
                or OrganicWireMessageType.Pong)
            {
                // A live waiter owns the response exclusively. Caching the same ApprovalRequired envelope
                // as well caused the next wait cycle to consume that stale intermediate response instead of
                // waiting for the final WorkResult on the same correlation id.
                if (responseWaiters.TryGetValue(envelope.CorrelationId, out var waiter))
                    waiter.TrySetResult(envelope);
                else
                    recentResponses[envelope.CorrelationId] = envelope;

                foreach (var stale in recentResponses.Where(pair => pair.Value.CreatedUtc < DateTimeOffset.UtcNow - TimeSpan.FromMinutes(10)).Select(pair => pair.Key).ToArray())
                    recentResponses.TryRemove(stale, out _);
            }

            var isCurrentHandshake = connectionId == connectedId && envelope.CorrelationId == connectedId && !State.IsLinked;
            switch (envelope.MessageType)
            {
                case OrganicWireMessageType.ApprovalRequired when isCurrentHandshake && TryRead<bool>(envelope, "LinkApproval", out var linkApproval) && linkApproval:
                    State.LinkApprovalRequestId = TryRead<Guid>(envelope, "ApprovalRequestId", out var requestId) && requestId != Guid.Empty ? requestId : null;
                    State.IsLinkApprovalPending = true;
                    Changed?.Invoke();
                    break;
                case OrganicWireMessageType.Error when isCurrentHandshake:
                    State.IsLinkApprovalPending = false;
                    State.LinkApprovalRequestId = null;
                    State.LastError = string.IsNullOrWhiteSpace(envelope.Error) ? "LocalGPT did not open the 1-Wire link." : envelope.Error;
                    Changed?.Invoke();
                    break;
                case OrganicWireMessageType.HelloAck when isCurrentHandshake:
                    State.IsLinkApprovalPending = false;
                    State.LinkApprovalRequestId = null;
                    var capabilityRequest = new OrganicWireEnvelope
                    {
                        MessageType = OrganicWireMessageType.CapabilityRequest,
                        CorrelationId = envelope.CorrelationId,
                        SourcePeerId = localPeerId,
                        TargetPeerId = connectedPeerId
                    };
                    pendingCapabilityRequestId = capabilityRequest.MessageId;
                    await SendEnvelopeCoreAsync(capabilityRequest, connectedWriter, connectedPeerId, isLoopback, cancellationToken).ConfigureAwait(false);
                    goto case OrganicWireMessageType.CapabilityResponse;
                case OrganicWireMessageType.CapabilityRequest:
                {
                    var localDirectory = await BuildLocalCapabilityDirectoryAsync(connectedPeerId, cancellationToken).ConfigureAwait(false);
                    await SendEnvelopeCoreAsync(new OrganicWireEnvelope
                    {
                        MessageType = OrganicWireMessageType.CapabilityResponse,
                        CorrelationId = envelope.CorrelationId,
                        ReplyToMessageId = envelope.MessageId,
                        SourcePeerId = localPeerId,
                        TargetPeerId = connectedPeerId,
                        Properties = localDirectory.Properties
                    }, connectedWriter, connectedPeerId, isLoopback, cancellationToken).ConfigureAwait(false);
                    lastAdvertisedCapabilityFingerprint = localDirectory.Fingerprint;
                    results.RecordEnvelope(envelope);
                    break;
                }
                case OrganicWireMessageType.SkillRequest:
                {
                    var localDirectory = await BuildLocalCapabilityDirectoryAsync(connectedPeerId, cancellationToken).ConfigureAwait(false);
                    await SendEnvelopeCoreAsync(new OrganicWireEnvelope
                    {
                        MessageType = OrganicWireMessageType.SkillResponse,
                        CorrelationId = envelope.CorrelationId,
                        ReplyToMessageId = envelope.MessageId,
                        SourcePeerId = localPeerId,
                        TargetPeerId = connectedPeerId,
                        Properties = new Dictionary<string, JsonElement>
                        {
                            ["Skills"] = JsonSerializer.SerializeToElement(localDirectory.Skills, codec.JsonOptions),
                            ["UiFeatures"] = JsonSerializer.SerializeToElement(localDirectory.UiFeatures, codec.JsonOptions)
                        }
                    }, connectedWriter, connectedPeerId, isLoopback, cancellationToken).ConfigureAwait(false);
                    results.RecordEnvelope(envelope);
                    break;
                }
                case OrganicWireMessageType.CapabilityResponse:
                case OrganicWireMessageType.SkillResponse:
                case OrganicWireMessageType.SkillStateUpdate:
                    // The protected TCP message belongs to the authenticated current connection.
                    // UDP discovery may expire or be suspended while connected; it cannot veto this directory.
                    if (connectionId != connectedId || !State.IsConnected)
                        break;
                    var currentPeer = discovery.GetPeer(connectedPeerId);
                    if (TryRead<List<OrganicCapabilityDescriptor>>(envelope, "Capabilities", out var remoteCapabilities))
                        State.RemoteCapabilities = remoteCapabilities ?? [];
                    if (TryRead<List<OrganicSkillDescriptor>>(envelope, "Skills", out var remoteSkills))
                        State.RemoteSkills = remoteSkills ?? [];
                    if (TryRead<List<OrganicUiFeatureDescriptor>>(envelope, "UiFeatures", out var remoteUiFeatures))
                        State.RemoteUiFeatures = remoteUiFeatures ?? [];
                    if (TryRead<List<OrganicHardwareDescriptor>>(envelope, "Hardware", out var remoteHardware))
                        State.RemoteHardware = remoteHardware ?? [];
                    if (currentPeer is not null)
                    {
                        if (TryRead<OrganicPeerAdvertisement>(envelope, "Peer", out var advertisedPeer) && advertisedPeer is not null)
                        {
                            advertisedPeer.Address = string.IsNullOrWhiteSpace(advertisedPeer.Address) || advertisedPeer.Address == "0.0.0.0"
                                ? currentPeer.Address : advertisedPeer.Address;
                            advertisedPeer.ServicePort = advertisedPeer.ServicePort <= 0 ? currentPeer.ServicePort : advertisedPeer.ServicePort;
                            advertisedPeer.DiscoveryPort = advertisedPeer.DiscoveryPort <= 0 ? currentPeer.DiscoveryPort : advertisedPeer.DiscoveryPort;
                            currentPeer = advertisedPeer;
                        }
                        currentPeer.Capabilities = State.RemoteCapabilities.ToList();
                        currentPeer.Skills = State.RemoteSkills.ToList();
                        currentPeer.UiFeatures = State.RemoteUiFeatures.ToList();
                        currentPeer.Hardware = State.RemoteHardware.ToList();
                        currentPeer.IsConnected = true;
                        discovery.Upsert(currentPeer);
                    }
                    if (isCurrentHandshake && envelope.MessageType == OrganicWireMessageType.CapabilityResponse &&
                        pendingCapabilityRequestId != Guid.Empty && envelope.ReplyToMessageId == pendingCapabilityRequestId)
                    {
                        pendingCapabilityRequestId = Guid.Empty;
                        State.IsLinked = true;
                        State.LastError = string.Empty;
                        // Publish catalog and permission changes made while link approval was pending.
                        SignalCapabilitySynchronization();
                    }
                    Changed?.Invoke();
                    results.RecordEnvelope(envelope);
                    break;
                case OrganicWireMessageType.WorkStatusRequest:
                {
                    if (connectionId != connectedId || !State.IsConnected || !State.IsLinked
                        || !string.Equals(envelope.TargetPeerId, localPeerId, StringComparison.OrdinalIgnoreCase)
                        || !TryRead<Guid>(envelope, "OriginalRequestMessageId", out var originalMessageId)
                        || originalMessageId == Guid.Empty)
                        break;

                    var properties = new Dictionary<string, JsonElement>();
                    if (envelope.CapabilityKey == "publisher.text.insert.propose" &&
                        TryRead<string>(envelope, "Target", out var target) && !string.IsNullOrWhiteSpace(target) &&
                        storyProposals.Get(connectedPeerId, originalMessageId, envelope.CorrelationId, target) is { } story)
                        properties["StoryProposal"] = JsonSerializer.SerializeToElement(story, codec.JsonOptions);

                    if (envelope.CapabilityKey == OrganicDocumentCreationStore.Capability &&
                        TryRead<Guid>(envelope, "RequestedSessionId", out var sessionId) &&
                        await documentCreations.GetStatusPropertiesAsync(connectedPeerId, originalMessageId, envelope.CorrelationId, sessionId,
                            transportSecurityPolicy.IsProtected(envelope), fileTransfers, codec.JsonOptions, cancellationToken).ConfigureAwait(false) is { } documentStatus)
                        properties = documentStatus;

                    if (properties.Count == 0)
                        break;

                    await SendEnvelopeCoreAsync(new OrganicWireEnvelope
                    {
                        MessageType = OrganicWireMessageType.WorkResult,
                        CorrelationId = envelope.CorrelationId,
                        ReplyToMessageId = originalMessageId,
                        SourcePeerId = localPeerId,
                        TargetPeerId = connectedPeerId,
                        CapabilityKey = envelope.CapabilityKey,
                        Properties = properties
                    }, connectedWriter, connectedPeerId, isLoopback, cancellationToken,
                        requireProtection: properties.ContainsKey("ResultJson") ||
                            properties.TryGetValue(OrganicDocumentCreationStore.ReceiptProperty, out var documentReceipt) &&
                            documentReceipt.TryGetProperty("Transcript", out _)).ConfigureAwait(false);
                    break;
                }
                case OrganicWireMessageType.Invoke:
                    StartInvoke(envelope, connectedId, connectedWriter, isLoopback, cancellationToken);
                    break;
                default:
                    // Media chunks go to the requesting waiter. Do not keep copies in the work history.
                    if (!string.Equals(envelope.CapabilityKey, PublisherGeneratedMediaService.CapabilityKey, StringComparison.Ordinal))
                        results.RecordEnvelope(envelope);
                    break;
            }

        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Could not handle organic message {envelope.MessageId} from {connectedPeerId}.");
            throw;
        }
    }

    /// <summary>
    /// Starts invoke as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="connectedId">Identifier of the connected to use for this operation.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    private void StartInvoke(OrganicWireEnvelope envelope, Guid connectedId, StreamWriter connectedWriter, bool isLoopback, CancellationToken cancellationToken)
    {
        try
        {
            var task = ProcessInvokeAsync(envelope, connectedId, connectedWriter, isLoopback, cancellationToken);
            if (!activeInvocations.TryAdd(envelope.MessageId, task))
                throw new InvalidOperationException($"Organic work message {envelope.MessageId} is already being processed.");

            task.GetAwaiter().OnCompleted(() => activeInvocations.TryRemove(envelope.MessageId, out _));

        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Could not start organic work message {envelope.MessageId}.");
            throw;
        }
    }

    /// <summary>
    /// Processes invoke as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="connectedId">Identifier of the connected to use for this operation.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ProcessInvokeAsync(OrganicWireEnvelope envelope, Guid connectedId, StreamWriter connectedWriter, bool isLoopback, CancellationToken cancellationToken)
    {
        try
        {
            var item = await work.ReceiveAsync(envelope, cancellationToken).ConfigureAwait(false);
            if (connectionId != connectedId || !State.IsConnected)
            {
                logger.LogDebug($"Organic work {item.Id} completed after its LocalGPT connection ended; the result remains available in PublisherStudio.");
                return;
            }
            var requireProtection = item.Status == OrganicWorkStatus.Completed && documentCreations.RequiresProtectedDocumentRequest(item.Request);
            await SendEnvelopeCoreAsync(envelopeFactory.CreateWorkEnvelope(item, localPeerId), connectedWriter, item.PeerId, isLoopback,
                cancellationToken, requireProtection).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Could not process or return organic work for {envelope.CapabilityKey}.");
        }
    }

    /// <summary>
    /// Builds the current local organic directory for a linked peer and a stable content fingerprint.
    /// </summary>
    /// <param name="connectedPeerId">Identifier of the connected peer to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<(List<OrganicCapabilityDescriptor> Capabilities,
        List<OrganicSkillDescriptor> Skills,
        List<OrganicUiFeatureDescriptor> UiFeatures,
        List<OrganicHardwareDescriptor> Hardware,
        Dictionary<string, JsonElement> Properties,
        string Fingerprint)> BuildLocalCapabilityDirectoryAsync(string connectedPeerId, CancellationToken cancellationToken)
    {
        try
        {
            var localCapabilities = (await capabilities.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false))
                .Select(capability => ApplyPermissionPolicy(connectedPeerId, capability))
                .Where(capability => capability.IsExposedToPeer)
                .OrderBy(capability => capability.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var localSkills = (await capabilities.GetSkillsAsync(cancellationToken).ConfigureAwait(false))
                .OrderBy(skill => skill.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var localUiFeatures = (await capabilities.GetUiFeaturesAsync(cancellationToken).ConfigureAwait(false))
                .OrderBy(feature => feature.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var localHardware = (await capabilities.GetHardwareAsync(cancellationToken).ConfigureAwait(false))
                .OrderBy(hardware => hardware.LaneKey, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var properties = new Dictionary<string, JsonElement>
            {
                ["Capabilities"] = JsonSerializer.SerializeToElement(localCapabilities, codec.JsonOptions),
                ["Skills"] = JsonSerializer.SerializeToElement(localSkills, codec.JsonOptions),
                ["UiFeatures"] = JsonSerializer.SerializeToElement(localUiFeatures, codec.JsonOptions),
                ["Hardware"] = JsonSerializer.SerializeToElement(localHardware, codec.JsonOptions)
            };
            // Skill/UI metadata contains observation timestamps. Hash the effective capability contracts instead so
            // unchanged linked peers do not receive a synthetic refresh on every observation cycle.
            var serialized = JsonSerializer.Serialize(localCapabilities, codec.JsonOptions);
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
            return (localCapabilities, localSkills, localUiFeatures, localHardware, properties, fingerprint);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not build the live PublisherStudio organic capability directory.");
            throw;
        }
    }

    /// <summary>
    /// Coalesces catalog and permission change notifications into the live asynchronous 1-Wire synchronization loop.
    /// </summary>
    private void SignalCapabilitySynchronization()
    {
        try
        {
            if (capabilitySynchronizationSignal.CurrentCount == 0)
            {
                try { capabilitySynchronizationSignal.Release(); }
                catch (SemaphoreFullException) { }
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not signal PublisherStudio live organic capability synchronization.");
        }
    }

    /// <summary>
    /// Keeps the already-linked LocalGPT peer synchronized with PublisherStudio capability changes without reconnecting either application.
    /// </summary>
    /// <param name="connectedId">Identifier of the connected to use for this operation.</param>
    /// <param name="connectedPeerId">Identifier of the connected peer to use for this operation.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SynchronizeLocalCapabilityDirectoryAsync(
        Guid connectedId,
        string connectedPeerId,
        StreamWriter connectedWriter,
        bool isLoopback,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await capabilitySynchronizationSignal.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (connectionId != connectedId || !State.IsConnected || !State.IsLinked)
                    continue;

                var localDirectory = await BuildLocalCapabilityDirectoryAsync(connectedPeerId, cancellationToken).ConfigureAwait(false);
                if (string.Equals(localDirectory.Fingerprint, lastAdvertisedCapabilityFingerprint, StringComparison.Ordinal))
                    continue;

                await SendEnvelopeCoreAsync(new OrganicWireEnvelope
                {
                    MessageType = OrganicWireMessageType.CapabilityResponse,
                    SourcePeerId = localPeerId,
                    TargetPeerId = connectedPeerId,
                    Properties = localDirectory.Properties
                }, connectedWriter, connectedPeerId, isLoopback, cancellationToken).ConfigureAwait(false);
                lastAdvertisedCapabilityFingerprint = localDirectory.Fingerprint;
                logger.LogInformation(
                    "Broadcast refreshed PublisherStudio organic directory with {CapabilityCount} capability(s) to linked LocalGPT peer {PeerId} without reconnecting.",
                    localDirectory.Capabilities.Count,
                    connectedPeerId);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("PublisherStudio live organic capability synchronization stopped with its 1-Wire connection.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "PublisherStudio live organic capability synchronization failed for peer {PeerId}.", connectedPeerId);
        }
    }

    /// <summary>
    /// Performs send envelope core as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="connectedWriter">Connected writer value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="targetPeerId">Identifier of the target peer to use for this operation.</param>
    /// <param name="isLoopback">Value indicating whether is loopback should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The GUID produced by the operation.</returns>
    /// <param name="requireProtection">Requires protection for the response even on a loopback connection.</param>
    private async Task<Guid> SendEnvelopeCoreAsync(OrganicWireEnvelope envelope, StreamWriter connectedWriter, string targetPeerId,
        bool isLoopback, CancellationToken cancellationToken, bool requireProtection = false)
    {
        var plaintext = string.Empty;
        var json = string.Empty;
        try
        {
            envelope.SourcePeerId = string.IsNullOrWhiteSpace(envelope.SourcePeerId) ? localPeerId : envelope.SourcePeerId;
            envelope.TargetPeerId = string.IsNullOrWhiteSpace(envelope.TargetPeerId) ? targetPeerId : envelope.TargetPeerId;
            // Captured before protection so the journal shows the payload that is about to be encrypted.
            plaintext = traffic.CapturePlaintext(envelope);
            await security.ProtectOutgoingAsync(envelope, cancellationToken).ConfigureAwait(false);
            var mustProtect = requireProtection || (!isLoopback && transportSecurityPolicy.RequiresProtectedTransport(envelope.MessageType));
            if (mustProtect && !transportSecurityPolicy.IsProtected(envelope))
                throw new CryptographicException("This organic 1-Wire response requires MFA-verified message protection.");
            json = codec.Serialize(envelope);
            await writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try { await connectedWriter.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false); }
            finally { writeGate.Release(); }
            JournalTcp(OrganicWireTrafficDirections.Sent, targetPeerId, json, envelope, plaintext, null);
            return envelope.CorrelationId;

        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            JournalTcp(OrganicWireTrafficDirections.Sent, targetPeerId, json, envelope, plaintext, ex.Message);
            logger.LogError(ex, $"Could not send organic message {envelope.MessageId} to {targetPeerId}.");
            throw;
        }
    }

    /// <summary>Journals one TCP 1-Wire packet of this connection; the journal itself never throws into the transport.</summary>
    /// <param name="direction">Sent or Received.</param>
    /// <param name="remotePeerId">The LocalGPT peer on the other end.</param>
    /// <param name="frame">The line exactly as it crossed the wire; empty when sending failed before serialization.</param>
    /// <param name="envelope">The envelope, decrypted for accepted incoming packets; null when the frame could not be parsed.</param>
    /// <param name="plaintext">The plaintext captured before protection for outgoing packets; empty to derive it from the envelope.</param>
    /// <param name="error">The rejection or failure reason; null for a packet that went through.</param>
    private void JournalTcp(string direction, string remotePeerId, string frame, OrganicWireEnvelope? envelope, string plaintext, string? error)
    {
        try
        {
            traffic.Record(new OrganicWireTrafficRecord
            {
                Direction = direction,
                Transport = OrganicWireTrafficTransports.Tcp,
                PeerId = remotePeerId,
                RemoteEndpoint = remoteEndpoint,
                RawFrame = frame,
                Envelope = envelope,
                PlaintextJson = plaintext,
                Error = error ?? string.Empty
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Journaling a {Direction} 1-Wire TCP packet for peer {PeerId} failed; the connection continues.", direction, remotePeerId);
        }
    }

    /// <summary>Journals the HTTP profile request and response that resolve a LocalGPT origin before the TCP transport opens.</summary>
    /// <param name="direction">Sent for the request line, Received for the response body.</param>
    /// <param name="origin">The LocalGPT application origin.</param>
    /// <param name="content">The request line or the response body.</param>
    /// <param name="error">The HTTP failure; null on success.</param>
    private void JournalProfile(string direction, string origin, string content, string? error)
    {
        try
        {
            traffic.Record(new OrganicWireTrafficRecord
            {
                Direction = direction,
                Transport = OrganicWireTrafficTransports.HttpJson,
                PeerId = string.Empty,
                RemoteEndpoint = origin,
                RawFrame = content,
                PlaintextJson = content,
                MessageType = "Profile",
                Error = error ?? string.Empty
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Journaling the LocalGPT 1-Wire profile {Direction} for {RemoteEndpoint} failed.", direction, origin);
        }
    }


    /// <summary>
    /// Performs disconnect core as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task DisconnectCoreAsync()
    {
        var oldPeerId = peerId;
        var oldConnectionId = connectionId;
        capabilities.Changed -= SignalCapabilitySynchronization;
        permissions.Changed -= SignalCapabilitySynchronization;
        connectionId = Guid.Empty;
        connectionCancellation?.Cancel();
        try
        {
            if (readLoop is not null && !readLoop.IsCompleted) await readLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            if (capabilitySynchronizationLoop is not null && !capabilitySynchronizationLoop.IsCompleted)
                await capabilitySynchronizationLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            var runningInvocations = activeInvocations.Values.ToArray();
            if (runningInvocations.Length > 0)
                await Task.WhenAll(runningInvocations).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { logger.LogDebug(ex, "Organic connection work ended during disconnect."); }
        reader?.Dispose();
        writer?.Dispose();
        client?.Dispose();
        connectionCancellation?.Dispose();
        client = null; reader = null; writer = null; connectionCancellation = null; readLoop = null; capabilitySynchronizationLoop = null; peerId = string.Empty;
        lastAdvertisedCapabilityFingerprint = string.Empty;
        pendingCapabilityRequestId = Guid.Empty;
        while (capabilitySynchronizationSignal.Wait(0)) { }
        runtimeState.Reset(oldConnectionId);
        State.IsConnected = false;
        State.IsLinked = false;
        State.IsLinkApprovalPending = false;
        State.LinkApprovalRequestId = null;
        State.PeerId = string.Empty;
        State.DisplayName = string.Empty;
        State.ConnectedUtc = null;
        State.LastError = string.Empty;
        State.RemoteCapabilities = [];
        State.RemoteSkills = [];
        State.RemoteUiFeatures = [];
        State.RemoteHardware = [];
        foreach (var waiter in responseWaiters.Values)
            waiter.TrySetException(new IOException("PublisherStudio disconnected from LocalGPT before the 1-Wire result arrived."));
        responseWaiters.Clear();
        if (!string.IsNullOrWhiteSpace(oldPeerId)) discovery.SetConnected(oldPeerId, false);
        Changed?.Invoke();
    }

    /// <summary>
    /// Attempts to read as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <typeparam name="T">Type used for t values handled by <see cref="LocalGptConnectionService"/>.</typeparam>
    /// <param name="envelope">Envelope value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="key">Key value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="value">Value value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryRead<T>(OrganicWireEnvelope envelope, string key, out T? value)
    {
        try
        {
            value = default;
            if (envelope.Properties is null || !envelope.Properties.TryGetValue(key, out var element)) return false;
            try { value = element.Deserialize<T>(codec.JsonOptions); return true; }
            catch (JsonException) { return false; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptConnectionService.TryRead failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Applies permission policy as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="requestedPeerId">Identifier of the requested peer to use for this operation.</param>
    /// <param name="capability">Capability value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <returns>The organic capability descriptor produced by the operation.</returns>
    private OrganicCapabilityDescriptor ApplyPermissionPolicy(string requestedPeerId, OrganicCapabilityDescriptor capability)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.ApplyPermissionPolicy.");
                    var rule = permissions.Resolve(requestedPeerId, capability.Key);
                    if (rule is null)
                        return capability;
                    capability.IsExposedToPeer = rule.IsExposed;
                    capability.AllowPeerInvocation = rule.AllowInvocation;
                    capability.RequiresFrontendUserConfirmation = rule.RequiresFrontendConfirmation;
                    capability.RequiresHumanConfirmation = rule.RequiresFrontendConfirmation;
                    capability.RequiresHumanInteractionOnTargetSystem = rule.RequiresFrontendConfirmation;
                    capability.InteractionEditor = rule.InteractionEditor;
                    capability.ConfigurationKey = $"publisher:{requestedPeerId}:{capability.Key}:{rule.Organ}";
                    return capability;
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.ApplyPermissionPolicy failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Normalizes address as part of the LocalGPT connection service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="address">Address value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <param name="hostName">Host name value supplied to the LocalGPT connection operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeAddress(string address, string hostName)
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.NormalizeAddress.");
                    if (string.IsNullOrWhiteSpace(address) || address is "0.0.0.0" or "::")
                        return string.Equals(hostName, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : hostName;
                    return address;
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.NormalizeAddress failed: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Releases resources owned by <see cref="LocalGptConnectionService"/> and leaves the LocalGPT connection workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            logger.LogTrace($"Entering LocalGptConnectionService.DisposeAsync.");
                    await DisconnectAsync().ConfigureAwait(false);
                    lifecycleGate.Dispose();
                    writeGate.Dispose();
                    capabilitySynchronizationSignal.Dispose();
    
        }
        catch (Exception exception)
        {
            logger.LogError(exception, $"LocalGptConnectionService.DisposeAsync failed: {exception.Message}");
            throw;
        }
    }
}

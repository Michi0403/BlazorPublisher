using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Security.Cryptography;

namespace PublisherStudio.Services.Streaming.Lan;

/// <summary>
/// Represents a LAN streaming server application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed class LanStreamingServer : IAsyncDisposable
{
    /// <summary>
    /// Stores the internal session state used by <see cref="LanStreamingServer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly MediaSession _session;
    /// <summary>
    /// Stores the logger used by <see cref="LanStreamingServer"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger<LanStreamingServer> _logger;
    /// <summary>Observes RTSP client work created by this LAN server.</summary>
    private readonly ISupervisedTaskRunner _taskRunner;
    /// <summary>Provides host-correct physical path comparison semantics.</summary>
    private readonly IPublisherPlatformRuntimeService _platform;
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to viewer gate state owned by <see cref="LanStreamingServer"/>.
    /// </summary>
    private readonly SemaphoreSlim _viewerGate;
    /// <summary>
    /// Stores the cancellation source used by <see cref="LanStreamingServer"/> to stop its current background or asynchronous operation.
    /// </summary>
    private readonly CancellationTokenSource _cancellation = new();
    /// <summary>
    /// Stores the internal app state used by <see cref="LanStreamingServer"/> while executing its surrounding workflow.
    /// </summary>
    private WebApplication? _app;
    /// <summary>
    /// Stores the internal run task state used by <see cref="LanStreamingServer"/> while executing its surrounding workflow.
    /// </summary>
    private Task? _runTask;
    /// <summary>
    /// Stores the internal rtsp server state used by <see cref="LanStreamingServer"/> while executing its surrounding workflow.
    /// </summary>
    private RtspLanServer? _rtspServer;

    /// <summary>
    /// Initializes a new <see cref="LanStreamingServer"/> instance and captures the dependencies or initial state required by its LAN streaming server workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <param name="taskRunner">Supervised task runner used by the LAN/RTSP server lifetime.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="platform">Publisher platform runtime service dependency used by the LAN streaming server workflow to provide the corresponding application capability.</param>
    public LanStreamingServer(MediaSession session, ISupervisedTaskRunner taskRunner, IPublisherPlatformRuntimeService platform, ILogger<LanStreamingServer> logger)
    {
        _session = session;
        _taskRunner = taskRunner;
        _platform = platform;
        _logger = logger;
        _viewerGate = new SemaphoreSlim(Math.Clamp(session.LanDefinition.ViewerLimit, 1, 10_000));
        AccessToken = session.LanDefinition.RequireAccessToken
            ? Convert.ToHexString(RandomNumberGenerator.GetBytes(18)).ToLowerInvariant()
            : string.Empty;
    }

    /// <summary>
    /// Gets the access token value that forms part of the LAN streaming server state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The access token value exposed by <see cref="LanStreamingServer"/>.</value>
    public string AccessToken { get; }
    /// <summary>
    /// Gets or sets the status value that forms part of the LAN streaming server state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The status value exposed by <see cref="LanStreamingServer"/>.</value>
    public string Status { get; private set; } = "stopped";
    /// <summary>
    /// Gets or sets the last error value that forms part of the LAN streaming server state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The last error value exposed by <see cref="LanStreamingServer"/>.</value>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the advertised host value that forms part of the LAN streaming server state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The advertised host value exposed by <see cref="LanStreamingServer"/>.</value>
    public string AdvertisedHost
    {
        get
        {
            var configured = _session.LanDefinition.BindAddress;
            if (IPAddress.TryParse(configured, out var address)
                && !IPAddress.Any.Equals(address)
                && !IPAddress.IPv6Any.Equals(address))
                return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();

            try
            {
                var candidate = Dns.GetHostEntry(Dns.GetHostName()).AddressList
                    .FirstOrDefault(item => item.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.IsLoopback(item));
                if (candidate is not null) return candidate.ToString();
            }
            catch { }
            return "127.0.0.1";
        }
    }

    /// <summary>
    /// Gets the token query value that forms part of the LAN streaming server state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The token query value exposed by <see cref="LanStreamingServer"/>.</value>
    public string TokenQuery => string.IsNullOrWhiteSpace(AccessToken) ? string.Empty : $"?token={Uri.EscapeDataString(AccessToken)}";
    /// <summary>
    /// Gets the browser URL that identifies the network or application endpoint associated with this LAN streaming server state.
    /// </summary>
    /// <value>The browser URL value exposed by <see cref="LanStreamingServer"/>.</value>
    public string? BrowserUrl => _session.LanDefinition.EnableBrowserWebRtc
        ? $"http://{AdvertisedHost}:{_session.LanDefinition.Port}/watch/{_session.Id:D}{TokenQuery}"
        : null;
    /// <summary>
    /// Gets the hls URL that identifies the network or application endpoint associated with this LAN streaming server state.
    /// </summary>
    /// <value>The hls URL value exposed by <see cref="LanStreamingServer"/>.</value>
    public string? HlsUrl => _session.LanDefinition.EnableHls
        ? $"http://{AdvertisedHost}:{_session.LanDefinition.Port}/stream/{_session.Id:D}/index.m3u8{TokenQuery}"
        : null;
    /// <summary>
    /// Gets the rtsp URL that identifies the network or application endpoint associated with this LAN streaming server state.
    /// </summary>
    /// <value>The rtsp URL value exposed by <see cref="LanStreamingServer"/>.</value>
    public string? RtspUrl => _session.LanDefinition.EnableRtsp
        ? $"rtsp://{AdvertisedHost}:{_session.LanDefinition.RtspPort}/publisherstudio{TokenQuery}"
        : null;

    /// <summary>
    /// Performs start for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    public void Start()
    {
    try
    {
            if (_runTask is not null || !_session.LanDefinition.Enabled) return;
            if (_session.LanDefinition.EnableRtsp && _rtspServer is null)
            {
                var address = ResolveAddress(_session.LanDefinition.BindAddress);
                _rtspServer = new RtspLanServer(_logger, address, _session.LanDefinition.RtspPort, _taskRunner, AccessToken);
                _session.RtspRelayPort = _rtspServer.RtpInputPort;
                _session.RtspUrl = RtspUrl ?? string.Empty;
                _rtspServer.Start();
            }
            _runTask = Task.Run(StartCoreAsync);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(Start)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(Start)} failed.");
        throw;
    }
}

    /// <summary>
    /// Starts core for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task StartCoreAsync()
    {
        try
        {
            var address = ResolveAddress(_session.LanDefinition.BindAddress);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(LanStreamingServer).Assembly.GetName().Name,
                Args = []
            });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options => options.Listen(address, _session.LanDefinition.Port));
            var app = builder.Build();
            app.UseWebSockets();
            app.Use(async (context, next) =>
            {
                if (!Authorize(context))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new { error = "A valid PublisherStudio LAN access token is required." }, context.RequestAborted).ConfigureAwait(false);
                    return;
                }
                if (!await _viewerGate.WaitAsync(TimeSpan.FromSeconds(2), context.RequestAborted).ConfigureAwait(false))
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    await context.Response.WriteAsJsonAsync(new { error = "The configured LAN viewer limit has been reached." }, context.RequestAborted).ConfigureAwait(false);
                    return;
                }
                try { await next().ConfigureAwait(false); }
                finally { _viewerGate.Release(); }
            });

            app.MapGet("/", () => Results.Redirect($"/watch/{_session.Id:D}{TokenQuery}"));
            app.MapGet("/health", () => Results.Ok(new { status = "ok", sessionId = _session.Id }));
            app.MapGet("/watch/{sessionId:guid}", (Guid sessionId) =>
            {
                if (sessionId != _session.Id || !_session.LanDefinition.EnableBrowserWebRtc) return Results.NotFound();
                return Results.Content(BuildWatchPage(), "text/html; charset=utf-8");
            });
            app.MapGet("/webrtc/{sessionId:guid}", async (HttpContext context, Guid sessionId) =>
            {
                if (sessionId != _session.Id || !_session.LanDefinition.EnableBrowserWebRtc || !context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = context.WebSockets.IsWebSocketRequest ? StatusCodes.Status404NotFound : StatusCodes.Status400BadRequest;
                    return;
                }
                using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
                await _session.WebRtc.RunViewerAsync(socket, context.RequestAborted).ConfigureAwait(false);
            });
            app.MapGet("/live/{sessionId:guid}", async (HttpContext context, Guid sessionId) =>
            {
                if (sessionId != _session.Id || !_session.LanDefinition.EnableBrowserWebRtc || !context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = context.WebSockets.IsWebSocketRequest ? StatusCodes.Status404NotFound : StatusCodes.Status400BadRequest;
                    return;
                }
                using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
                var subscription = _session.SubscribeIngest();
                try
                {
                    if (subscription.InitializationChunk is { Length: > 0 } initialization)
                        await socket.SendAsync(initialization, WebSocketMessageType.Binary, true, context.RequestAborted).ConfigureAwait(false);
                    await foreach (var chunk in subscription.Reader.ReadAllAsync(context.RequestAborted).ConfigureAwait(false))
                    {
                        if (socket.State != WebSocketState.Open) break;
                        await socket.SendAsync(chunk, WebSocketMessageType.Binary, true, context.RequestAborted).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
                catch (WebSocketException) { }
                finally
                {
                    _session.UnsubscribeIngest(subscription.Id);
                    if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    {
                        try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "PublisherStudio stream ended", CancellationToken.None).ConfigureAwait(false); }
                        catch { }
                    }
                }
            });
            app.MapGet("/stream/{sessionId:guid}/{**asset}", async (HttpContext context, Guid sessionId, string? asset) =>
            {
                if (sessionId != _session.Id || string.IsNullOrWhiteSpace(_session.HlsDirectory))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                var candidate = SafeAssetPath(_session.HlsDirectory, asset);
                if (candidate is null || !File.Exists(candidate))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                if (Path.GetExtension(candidate).Equals(".m3u8", StringComparison.OrdinalIgnoreCase))
                {
                    var playlist = await File.ReadAllLinesAsync(candidate, context.RequestAborted).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(AccessToken))
                    {
                        for (var index = 0; index < playlist.Length; index++)
                        {
                            var line = playlist[index].Trim();
                            if (line.Length == 0 || line.StartsWith('#')) continue;
                            playlist[index] = AppendToken(line);
                        }
                    }
                    context.Response.ContentType = "application/vnd.apple.mpegurl";
                    context.Response.Headers.CacheControl = "no-store";
                    await context.Response.WriteAsync(string.Join('\n', playlist), context.RequestAborted).ConfigureAwait(false);
                    return;
                }
                context.Response.ContentType = Path.GetExtension(candidate).ToLowerInvariant() switch
                {
                    ".ts" => "video/mp2t",
                    ".m4s" => "video/iso.segment",
                    ".mp4" => "video/mp4",
                    _ => "application/octet-stream"
                };
                context.Response.Headers.CacheControl = "no-store";
                var fileStream = File.OpenRead(candidate);
                await using var configuredFileStreamAsyncDisposal = fileStream.ConfigureAwait(false);
                context.Response.ContentLength = fileStream.Length;
                await fileStream.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
            });

            _app = app;
            Status = "starting";
            await app.StartAsync(_cancellation.Token).ConfigureAwait(false);
            Status = "listening";
            await app.WaitForShutdownAsync(_cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
            Status = "stopped";
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "LAN streaming server failed for media session {SessionId}.", _session.Id);
            LastError = exception.Message;
            Status = "error";
        }
    }

    /// <summary>
    /// Builds watch page for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <returns>The string produced by the operation.</returns>
    private string BuildWatchPage()
    {
    try
    {
            var playlist = $"/stream/{_session.Id:D}/index.m3u8{TokenQuery}";
            var websocket = $"/live/{_session.Id:D}{TokenQuery}";
            var webRtc = $"/webrtc/{_session.Id:D}{TokenQuery}";
            var hlsParagraph = _session.LanDefinition.EnableHls
                ? $"<p>VLC can open <a href=\"{WebUtility.HtmlEncode(playlist)}\">the HLS network stream</a>.</p>"
                : string.Empty;
            var rtspParagraph = _session.LanDefinition.EnableRtsp
                ? $"<p>VLC can also open <code>{WebUtility.HtmlEncode(RtspUrl)}</code>.</p>"
                : string.Empty;
            var announcedMime = string.IsNullOrWhiteSpace(_session.Ingest?.Codec)
                ? "video/webm;codecs=vp9,opus"
                : _session.Ingest.Codec;
            var mimeJson = JsonSerializer.Serialize(announcedMime);
            return $$"""
    <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
    <title>{{WebUtility.HtmlEncode(_session.Name)}}</title>
    <style>html,body{margin:0;background:#050b16;color:#e5eefc;font:16px system-ui;height:100%}main{display:grid;place-items:center;min-height:100%}section{width:min(96vw,1200px)}video{display:block;width:100%;background:#000;box-shadow:0 18px 60px #0008}p{color:#a9bad2}a,code{color:#7dd3fc}#status[data-state=error]{color:#fda4af}</style></head>
    <body><main><section><h1>{{WebUtility.HtmlEncode(_session.Name)}}</h1><video id="program" controls autoplay playsinline></video><p id="status">Connecting to PublisherStudio…</p>{{hlsParagraph}}{{rtspParagraph}}</section></main>
    <script>
    (() => {
      const video = document.getElementById('program');
      const status = document.getElementById('status');
      const protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
      const setError = text => { status.textContent = text; status.dataset.state = 'error'; };
      const startWebM = () => {
        const announced = {{mimeJson}};
        const candidates = [announced, 'video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm'];
        if (!window.MediaSource) { setError('This browser has no MediaSource support. Open the HLS or RTSP address in VLC.'); return; }
        const mime = candidates.find(value => value && MediaSource.isTypeSupported(value));
        if (!mime) { setError('This browser cannot play the fallback WebM profile. Open HLS or RTSP in VLC.'); return; }
        const mediaSource = new MediaSource(); const queue = []; let sourceBuffer;
        const pump = () => {
          if (!sourceBuffer || sourceBuffer.updating || mediaSource.readyState !== 'open') return;
          try {
            if (sourceBuffer.buffered.length && sourceBuffer.buffered.end(0) - sourceBuffer.buffered.start(0) > 45) {
              sourceBuffer.remove(sourceBuffer.buffered.start(0), Math.max(sourceBuffer.buffered.start(0), sourceBuffer.buffered.end(0) - 30)); return;
            }
            const next = queue.shift(); if (next) sourceBuffer.appendBuffer(next);
          } catch (error) { setError(error.message || String(error)); }
        };
        mediaSource.addEventListener('sourceopen', () => {
          sourceBuffer = mediaSource.addSourceBuffer(mime); try { sourceBuffer.mode = 'sequence'; } catch { } sourceBuffer.addEventListener('updateend', pump);
          const socket = new WebSocket(protocol + '//' + location.host + '{{websocket}}'); socket.binaryType = 'arraybuffer';
          socket.addEventListener('open', () => { status.textContent = 'Live · WebM fallback'; });
          socket.addEventListener('message', event => { queue.push(new Uint8Array(event.data)); pump(); });
          socket.addEventListener('close', () => { status.textContent = 'Stream ended.'; });
          socket.addEventListener('error', () => setError('The browser stream failed. VLC/HLS or RTSP may still be available.'));
        }, { once:true });
        video.src = URL.createObjectURL(mediaSource); video.play().catch(() => undefined);
      };
      const startWebRtc = async () => {
        if (typeof RTCPeerConnection === 'undefined') { startWebM(); return; }
        const peer = new RTCPeerConnection({ iceServers: [] });
        peer.addTransceiver('video', { direction:'recvonly' }); peer.addTransceiver('audio', { direction:'recvonly' });
        peer.addEventListener('track', event => { if (event.streams[0]) video.srcObject = event.streams[0]; else video.srcObject = new MediaStream([event.track]); video.play().catch(() => undefined); });
        const socket = new WebSocket(protocol + '//' + location.host + '{{webRtc}}');
        const pendingCandidates = [];
        const send = value => { if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify(value)); };
        peer.addEventListener('icecandidate', event => { if (event.candidate) send({ type:'viewer-candidate', candidate:event.candidate }); });
        socket.addEventListener('open', async () => {
          try { const offer = await peer.createOffer(); await peer.setLocalDescription(offer); send({ type:'viewer-offer', sdp:offer.sdp }); status.textContent = 'Connecting · WebRTC'; }
          catch (error) { socket.close(); peer.close(); startWebM(); }
        });
        socket.addEventListener('message', async event => {
          let message; try { message = JSON.parse(event.data); } catch { return; }
          try {
            if (message.type === 'publisher-answer') { await peer.setRemoteDescription({ type:'answer', sdp:message.sdp }); while (pendingCandidates.length) await peer.addIceCandidate(pendingCandidates.shift()); status.textContent = 'Live · WebRTC'; }
            else if (message.type === 'publisher-candidate' && message.candidate) { if (peer.remoteDescription) await peer.addIceCandidate(message.candidate); else pendingCandidates.push(message.candidate); }
            else if (message.type === 'publisher-unavailable' || message.type === 'publisher-error') { throw new Error(message.message || 'Publisher unavailable'); }
          } catch { try { socket.close(); peer.close(); } catch { } startWebM(); }
        });
        socket.addEventListener('error', () => { try { peer.close(); } catch { } startWebM(); });
        peer.addEventListener('connectionstatechange', () => { if (peer.connectionState === 'failed') { try { socket.close(); peer.close(); } catch { } startWebM(); } });
      };
      startWebRtc();
    })();
    </script></body></html>
    """;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(BuildWatchPage)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(BuildWatchPage)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs authorize for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool Authorize(HttpContext context)
    {
    try
    {
            if (string.IsNullOrWhiteSpace(AccessToken)) return true;
            var query = context.Request.Query["token"].ToString();
            if (CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(query),
                System.Text.Encoding.UTF8.GetBytes(AccessToken))) return true;
            var authorization = context.Request.Headers.Authorization.ToString();
            return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                && CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(authorization[7..].Trim()),
                    System.Text.Encoding.UTF8.GetBytes(AccessToken));
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(Authorize)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(Authorize)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs append token for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <param name="uri">Uri value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string AppendToken(string uri)
    {
    try
    {
            var separator = uri.Contains('?') ? '&' : '?';
            return $"{uri}{separator}token={Uri.EscapeDataString(AccessToken)}";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(AppendToken)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(AppendToken)} failed.");
        throw;
    }
}

    /// <summary>
    /// Resolves address for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <returns>The IP address produced by the operation.</returns>
    private IPAddress ResolveAddress(string value)
    {
    try
    {
            if (IPAddress.TryParse(value, out var address)) return address;
            if (string.Equals(value, "localhost", StringComparison.OrdinalIgnoreCase)) return IPAddress.Loopback;
            throw new InvalidOperationException("LAN bind address must be an explicit IPv4 or IPv6 address.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(ResolveAddress)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(ResolveAddress)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs safe asset path for <see cref="LanStreamingServer"/>, keeping the operation consistent with the state and invariants of the surrounding LAN streaming server workflow.
    /// </summary>
    /// <param name="rootDirectory">Root directory value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <param name="asset">Asset value supplied to the LAN streaming server operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? SafeAssetPath(string rootDirectory, string? asset)
    {
    try
    {
            var root = Path.GetFullPath(rootDirectory);
            var relative = string.IsNullOrWhiteSpace(asset) ? "index.m3u8" : asset.Replace('/', Path.DirectorySeparatorChar);
            var candidate = Path.GetFullPath(Path.Combine(root, relative));
            return _platform.IsSameOrDescendantPath(root, candidate) ? candidate : null;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(SafeAssetPath)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(SafeAssetPath)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="LanStreamingServer"/> and leaves the LAN streaming server workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
    try
    {
            _cancellation.Cancel();
            if (_app is not null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await _app.StopAsync(timeout.Token).ConfigureAwait(false); } catch { }
                await _app.DisposeAsync().ConfigureAwait(false);
            }
            if (_runTask is not null)
            {
                try { await _runTask.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); } catch { }
            }
            if (_rtspServer is not null)
            {
                try { await _rtspServer.DisposeAsync().ConfigureAwait(false); } catch { }
                _rtspServer = null;
            }
            _viewerGate.Dispose();
            _cancellation.Dispose();
            Status = "stopped";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(DisposeAsync)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(LanStreamingServer)}.{nameof(DisposeAsync)} failed.");
        throw;
    }
}
}

/// <summary>
/// Represents a media LAN definition application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed class MediaLanDefinition
{
    /// <summary>
    /// Gets or sets a value indicating whether the option is enabled applies to the media LAN definition state.
    /// </summary>
    /// <value>The enabled value exposed by <see cref="MediaLanDefinition"/>.</value>
    public bool Enabled { get; set; }
    /// <summary>
    /// Gets or sets the bind address that identifies the network or application endpoint associated with this media LAN definition state.
    /// </summary>
    /// <value>The bind address value exposed by <see cref="MediaLanDefinition"/>.</value>
    public string BindAddress { get; set; } = "127.0.0.1";
    /// <summary>
    /// Gets or sets the port value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The port value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int Port { get; set; } = 17848;
    /// <summary>
    /// Gets or sets the width value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The width value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int Width { get; set; } = 1920;
    /// <summary>
    /// Gets or sets the height value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The height value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int Height { get; set; } = 1080;
    /// <summary>
    /// Gets or sets the frame rate value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The frame rate value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int FrameRate { get; set; } = 60;
    /// <summary>
    /// Gets or sets the video bitrate kbps value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The video bitrate kbps value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int VideoBitrateKbps { get; set; } = 8000;
    /// <summary>Gets or sets the audio bitrate kbps value used by LAN HLS and RTSP encoders.</summary>
    /// <value>The audio bitrate kbps value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int AudioBitrateKbps { get; set; } = 160;
    /// <summary>
    /// Gets or sets a value indicating whether browser web rtc applies to the media LAN definition state.
    /// </summary>
    /// <value>The enable browser web rtc value exposed by <see cref="MediaLanDefinition"/>.</value>
    public bool EnableBrowserWebRtc { get; set; } = true;
    /// <summary>
    /// Gets or sets a value indicating whether hls applies to the media LAN definition state.
    /// </summary>
    /// <value>The enable hls value exposed by <see cref="MediaLanDefinition"/>.</value>
    public bool EnableHls { get; set; } = true;
    /// <summary>
    /// Gets or sets a value indicating whether rtsp applies to the media LAN definition state.
    /// </summary>
    /// <value>The enable rtsp value exposed by <see cref="MediaLanDefinition"/>.</value>
    public bool EnableRtsp { get; set; }
    /// <summary>
    /// Gets or sets the rtsp port value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The rtsp port value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int RtspPort { get; set; } = 8554;
    /// <summary>
    /// Gets or sets a value indicating whether access token applies to the media LAN definition state.
    /// </summary>
    /// <value>The require access token value exposed by <see cref="MediaLanDefinition"/>.</value>
    public bool RequireAccessToken { get; set; } = true;
    /// <summary>
    /// Gets or sets the viewer limit value that forms part of the media LAN definition state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The viewer limit value exposed by <see cref="MediaLanDefinition"/>.</value>
    public int ViewerLimit { get; set; } = 50;
}

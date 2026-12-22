using PublisherStudio.BusinessObjects;
using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using TextEncoding = global::System.Text.Encoding;

namespace PublisherStudio.Services.Streaming.Chat;

/// <summary>
/// Coordinates platform chat behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
public sealed class PlatformChatService : IAsyncDisposable
{
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="PlatformChatService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// Stores the internal session state used by <see cref="PlatformChatService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly MediaSession _session;
    /// <summary>
    /// Stores the logger used by <see cref="PlatformChatService"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger<PlatformChatService> _logger;
    /// <summary>
    /// Stores the in-memory adapters collection maintained internally by <see cref="PlatformChatService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, IPlatformChatAdapter> _adapters = new();
    /// <summary>
    /// Stores the in-memory history collection maintained internally by <see cref="PlatformChatService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, ConcurrentQueue<PlatformChatMessage>> _history = new();
    /// <summary>
    /// Stores the in-memory subscribers collection maintained internally by <see cref="PlatformChatService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, Channel<PlatformChatMessage>>> _subscribers = new();
    /// <summary>
    /// Stores the cancellation source used by <see cref="PlatformChatService"/> to stop its current background or asynchronous operation.
    /// </summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>
    /// Initializes a new <see cref="PlatformChatService"/> instance and captures the dependencies or initial state required by its platform chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the platform chat operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    public PlatformChatService(MediaSession session, ILogger<PlatformChatService> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <summary>
    /// Gets the status collection maintained or exposed by this platform chat instance for downstream processing.
    /// </summary>
    /// <value>The status value exposed by <see cref="PlatformChatService"/>.</value>
    public IReadOnlyDictionary<Guid, string> Status => _adapters.ToDictionary(pair => pair.Key, pair => pair.Value.Status);

    /// <summary>
    /// Performs start as part of the platform chat service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    public void Start()
    {
        try
        {
            _logger.LogTrace("Starting platform chat for media session {SessionId}.", _session.Id);
            foreach (var output in _session.OutputDefinitions.Where(item => item.ChatEnabled))
            {
                IPlatformChatAdapter? adapter = output.Provider switch
                {
                    0 when HasChatConfiguration(output) => new TwitchIrcChatAdapter(_logger, output, Publish, _lifetime.Token),
                    1 when HasChatConfiguration(output) => new YouTubeLiveChatAdapter(_logger, output, Publish, _lifetime.Token),
                    _ => null
                };
                if (adapter is null || !_adapters.TryAdd(output.OutputId, adapter)) continue;
                adapter.Start();
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not start platform chat for media session {SessionId}.", _session.Id);
            throw;
        }
    }

    /// <summary>
    /// Performs send as part of the platform chat service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="outputId">Identifier of the output to use for this operation.</param>
    /// <param name="message">Message value supplied to the platform chat operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public async Task<bool> SendAsync(Guid outputId, string message, CancellationToken cancellationToken)
    {
    try
    {
            if (!_adapters.TryGetValue(outputId, out var adapter) || string.IsNullOrWhiteSpace(message)) return false;
            await adapter.SendAsync(message.Trim(), cancellationToken).ConfigureAwait(false);
            return true;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(SendAsync)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(SendAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs run subscriber as part of the platform chat service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="outputId">Identifier of the output to use for this operation.</param>
    /// <param name="socket">Socket value supplied to the platform chat operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task RunSubscriberAsync(Guid outputId, WebSocket socket, CancellationToken cancellationToken)
    {
        if (!_session.OutputDefinitions.Any(item => item.OutputId == outputId))
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Unknown output", cancellationToken).ConfigureAwait(false);
            return;
        }

        var subscriberId = Guid.NewGuid();
        var channel = Channel.CreateBounded<PlatformChatMessage>(new BoundedChannelOptions(256)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        var outputSubscribers = _subscribers.GetOrAdd(outputId, _ => new ConcurrentDictionary<Guid, Channel<PlatformChatMessage>>());
        outputSubscribers[subscriberId] = channel;
        try
        {
            if (_history.TryGetValue(outputId, out var history))
                foreach (var item in history.ToArray()) channel.Writer.TryWrite(item);

            await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                if (socket.State != WebSocketState.Open) break;
                var payload = JsonSerializer.SerializeToUtf8Bytes(item, JsonOptions);
                await socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (WebSocketException exception)
        {
            _logger.LogWarning(exception, "Platform-chat subscriber disconnected for output {OutputId}.", outputId);
        }
        finally
        {
            outputSubscribers.TryRemove(subscriberId, out _);
            channel.Writer.TryComplete();
            if (outputSubscribers.IsEmpty) _subscribers.TryRemove(outputId, out _);
        }
    }

    /// <summary>
    /// Determines whether chat configuration as part of the platform chat service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="output">Output value supplied to the platform chat operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool HasChatConfiguration(MediaOutputDefinition output) {
    try
    {
        return !string.IsNullOrWhiteSpace(output.ChannelId)
        && !string.IsNullOrWhiteSpace(output.ChatSecret)
        && (output.Provider != 0 || !string.IsNullOrWhiteSpace(output.AccountName));
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(HasChatConfiguration)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(HasChatConfiguration)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs publish as part of the platform chat service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="message">Message value supplied to the platform chat operation and used when producing its result.</param>
    private void Publish(PlatformChatMessage message)
    {
    try
    {
            var history = _history.GetOrAdd(message.OutputId, _ => new ConcurrentQueue<PlatformChatMessage>());
            history.Enqueue(message);
            while (history.Count > 200 && history.TryDequeue(out _)) { }
            if (!_subscribers.TryGetValue(message.OutputId, out var subscribers)) return;
            foreach (var subscriber in subscribers.Values) subscriber.Writer.TryWrite(message);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(Publish)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(PlatformChatService)}.{nameof(Publish)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="PlatformChatService"/> and leaves the platform chat workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            _lifetime.Cancel();
            foreach (var subscribers in _subscribers.Values)
                foreach (var channel in subscribers.Values) channel.Writer.TryComplete();
            _subscribers.Clear();
            foreach (var adapter in _adapters.Values)
                try { await adapter.DisposeAsync().ConfigureAwait(false); }
                catch (Exception exception) { _logger.LogWarning(exception, "Could not dispose a platform-chat adapter."); }
            _adapters.Clear();
            _lifetime.Dispose();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("PlatformChatService.DisposeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>
/// Defines the contract for platform chat adapter behavior, allowing callers to depend on the capability without coupling to a concrete implementation.
/// </summary>
internal interface IPlatformChatAdapter : IAsyncDisposable
{
    /// <summary>
    /// Gets the status value that forms part of the platform chat adapter state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The status value exposed by <see cref="IPlatformChatAdapter"/>.</value>
    string Status { get; }
    /// <summary>
    /// Performs start for <see cref="IPlatformChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding platform chat adapter workflow.
    /// </summary>
    void Start();
    /// <summary>
    /// Performs send for <see cref="IPlatformChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding platform chat adapter workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the platform chat adapter operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    Task SendAsync(string message, CancellationToken cancellationToken);
}

/// <summary>
/// Represents a twitch irc chat adapter application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
internal sealed class TwitchIrcChatAdapter : IPlatformChatAdapter
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger diagnosticLogger;
    /// <summary>
    /// Stores the internal output state used by <see cref="TwitchIrcChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly MediaOutputDefinition _output;
    /// <summary>
    /// Stores the internal publish state used by <see cref="TwitchIrcChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Action<PlatformChatMessage> _publish;
    /// <summary>
    /// Stores the cancellation source used by <see cref="TwitchIrcChatAdapter"/> to stop its current background or asynchronous operation.
    /// </summary>
    private readonly CancellationTokenSource _lifetime;
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to send gate state owned by <see cref="TwitchIrcChatAdapter"/>.
    /// </summary>
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    /// <summary>
    /// Stores the internal run task state used by <see cref="TwitchIrcChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private Task? _runTask;
    /// <summary>
    /// Stores the internal writer state used by <see cref="TwitchIrcChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private StreamWriter? _writer;

    /// <summary>
    /// Initializes a new <see cref="TwitchIrcChatAdapter"/> instance and captures the dependencies or initial state required by its twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="output">Output value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <param name="publish">Publish value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <param name="sessionToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="diagnosticLogger">Logger supplied by the owning scope.</param>
    public TwitchIrcChatAdapter(ILogger diagnosticLogger, MediaOutputDefinition output, Action<PlatformChatMessage> publish, CancellationToken sessionToken)
    {
        this.diagnosticLogger = diagnosticLogger;
        _output = output;
        _publish = publish;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
    }

    /// <summary>
    /// Gets or sets the status value that forms part of the twitch irc chat adapter state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The status value exposed by <see cref="TwitchIrcChatAdapter"/>.</value>
    public string Status { get; private set; } = "configured";
    /// <summary>
    /// Performs start for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    public void Start() {
    try
    {
        _runTask ??= Task.Run(RunAsync);
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.Start failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs send for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task SendAsync(string message, CancellationToken cancellationToken)
    {
    try
    {
            var writer = _writer ?? throw new InvalidOperationException("Twitch Chat is not connected.");
            await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try { await writer.WriteLineAsync($"PRIVMSG #{NormalizeChannel(_output.ChannelId)} :{SanitizeMessage(message)}").ConfigureAwait(false); }
            finally { _sendGate.Release(); }
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.SendAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs run for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RunAsync()
    {
    try
    {
            var attempt = 0;
            while (!_lifetime.IsCancellationRequested)
            {
                try
                {
                    Status = "connecting";
                    using var client = new TcpClient();
                    await client.ConnectAsync("irc.chat.twitch.tv", 6697, _lifetime.Token).ConfigureAwait(false);
                    var ssl = new SslStream(client.GetStream(), false);
                    await using var configuredSslAsyncDisposal = ssl.ConfigureAwait(false);
                    await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                    {
                        TargetHost = "irc.chat.twitch.tv",
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
                    }, _lifetime.Token).ConfigureAwait(false);
                    using var reader = new StreamReader(ssl, TextEncoding.UTF8, false, 1024, leaveOpen: true);
                    var writer = new StreamWriter(ssl, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" };
                    await using var configuredWriterAsyncDisposal = writer.ConfigureAwait(false);
                    _writer = writer;
                    var token = _output.ChatSecret.StartsWith("oauth:", StringComparison.OrdinalIgnoreCase)
                        ? _output.ChatSecret
                        : "oauth:" + _output.ChatSecret;
                    await writer.WriteLineAsync("CAP REQ :twitch.tv/tags twitch.tv/commands").ConfigureAwait(false);
                    await writer.WriteLineAsync("PASS " + token).ConfigureAwait(false);
                    await writer.WriteLineAsync("NICK " + NormalizeAccount(_output.AccountName)).ConfigureAwait(false);
                    await writer.WriteLineAsync("JOIN #" + NormalizeChannel(_output.ChannelId)).ConfigureAwait(false);
                    Status = "connected";
                    attempt = 0;

                    while (!_lifetime.IsCancellationRequested && await reader.ReadLineAsync(_lifetime.Token).ConfigureAwait(false) is { } line)
                    {
                        if (line.StartsWith("PING ", StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("PONG " + line[5..]).ConfigureAwait(false);
                            continue;
                        }
                        if (TryParsePrivMsg(line, out var message)) _publish(message);
                    }
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    Status = "error: " + exception.Message;
                }
                finally { _writer = null; }

                attempt = Math.Min(6, attempt + 1);
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), _lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            Status = "stopped";
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.RunAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Attempts to parse priv msg for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="line">Line value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryParsePrivMsg(string line, out PlatformChatMessage message)
    {
    try
    {
            message = default!;
            var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var cursor = line;
            if (cursor.StartsWith('@'))
            {
                var separator = cursor.IndexOf(' ');
                if (separator < 0) return false;
                foreach (var pair in cursor[1..separator].Split(';'))
                {
                    var equals = pair.IndexOf('=');
                    tags[equals < 0 ? pair : pair[..equals]] = equals < 0 ? string.Empty : DecodeTag(pair[(equals + 1)..]);
                }
                cursor = cursor[(separator + 1)..];
            }
            var marker = " PRIVMSG #";
            var command = cursor.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (command < 0) return false;
            var messageSeparator = cursor.IndexOf(" :", command, StringComparison.Ordinal);
            if (messageSeparator < 0) return false;
            var prefixEnd = cursor.IndexOf('!');
            var fallbackName = prefixEnd > 1 ? cursor[1..prefixEnd] : "Viewer";
            var author = tags.GetValueOrDefault("display-name", fallbackName);
            var timestamp = DateTimeOffset.UtcNow;
            if (long.TryParse(tags.GetValueOrDefault("tmi-sent-ts"), out var milliseconds))
                timestamp = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
            message = new PlatformChatMessage(
                tags.GetValueOrDefault("id", Guid.NewGuid().ToString("N")),
                _output.OutputId,
                "Twitch",
                _output.ChannelId,
                tags.GetValueOrDefault("user-id", fallbackName),
                author,
                string.Empty,
                cursor[(messageSeparator + 2)..],
                timestamp,
                tags.GetValueOrDefault("color", string.Empty),
                tags.GetValueOrDefault("badges", string.Empty));
            return true;
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.TryParsePrivMsg failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Normalizes account for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeAccount(string value) {
    try
    {
        return new(value.Trim().ToLowerInvariant().Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.NormalizeAccount failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
    /// <summary>
    /// Normalizes channel for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeChannel(string value) {
    try
    {
        return NormalizeAccount(value.TrimStart('#'));
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.NormalizeChannel failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
    /// <summary>
    /// Performs sanitize message for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string SanitizeMessage(string value) {
    try
    {
        return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.SanitizeMessage failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
    /// <summary>
    /// Performs decode tag for <see cref="TwitchIrcChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding twitch irc chat adapter workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the twitch irc chat adapter operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string DecodeTag(string value) {
    try
    {
        return value.Replace("\\s", " ").Replace("\\:", ";").Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\\\", "\\");
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.DecodeTag failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="TwitchIrcChatAdapter"/> and leaves the twitch irc chat adapter workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
    try
    {
            _lifetime.Cancel();
            if (_runTask is not null) try { await _runTask.ConfigureAwait(false); } catch { }
            _sendGate.Dispose();
            _lifetime.Dispose();
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("TwitchIrcChatAdapter.DisposeAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
}

/// <summary>
/// Represents a you tube live chat adapter application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
internal sealed class YouTubeLiveChatAdapter : IPlatformChatAdapter
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger diagnosticLogger;
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="YouTubeLiveChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// Stores the internal output state used by <see cref="YouTubeLiveChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly MediaOutputDefinition _output;
    /// <summary>
    /// Stores the internal publish state used by <see cref="YouTubeLiveChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Action<PlatformChatMessage> _publish;
    /// <summary>
    /// Stores the cancellation source used by <see cref="YouTubeLiveChatAdapter"/> to stop its current background or asynchronous operation.
    /// </summary>
    private readonly CancellationTokenSource _lifetime;
    /// <summary>
    /// Stores the HTTP client dependency used by <see cref="YouTubeLiveChatAdapter"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    /// <summary>
    /// Stores the internal run task state used by <see cref="YouTubeLiveChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private Task? _runTask;
    /// <summary>
    /// Stores the internal page token state used by <see cref="YouTubeLiveChatAdapter"/> while executing its surrounding workflow.
    /// </summary>
    private string _pageToken = string.Empty;
    /// <summary>
    /// Stores the in-memory seen collection maintained internally by <see cref="YouTubeLiveChatAdapter"/> for its current workflow state.
    /// </summary>
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new <see cref="YouTubeLiveChatAdapter"/> instance and captures the dependencies or initial state required by its you tube live chat adapter workflow.
    /// </summary>
    /// <param name="output">Output value supplied to the you tube live chat adapter operation and used when producing its result.</param>
    /// <param name="publish">Publish value supplied to the you tube live chat adapter operation and used when producing its result.</param>
    /// <param name="sessionToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="diagnosticLogger">Logger supplied by the owning scope.</param>
    public YouTubeLiveChatAdapter(ILogger diagnosticLogger, MediaOutputDefinition output, Action<PlatformChatMessage> publish, CancellationToken sessionToken)
    {
        this.diagnosticLogger = diagnosticLogger;
        _output = output;
        _publish = publish;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
        _http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", output.ChatSecret);
    }

    /// <summary>
    /// Gets or sets the status value that forms part of the you tube live chat adapter state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The status value exposed by <see cref="YouTubeLiveChatAdapter"/>.</value>
    public string Status { get; private set; } = "configured";
    /// <summary>
    /// Performs start for <see cref="YouTubeLiveChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding you tube live chat adapter workflow.
    /// </summary>
    public void Start() {
    try
    {
        _runTask ??= Task.Run(RunAsync);
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("YouTubeLiveChatAdapter.Start failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs send for <see cref="YouTubeLiveChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding you tube live chat adapter workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the you tube live chat adapter operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task SendAsync(string message, CancellationToken cancellationToken)
    {
    try
    {
            var body = JsonSerializer.Serialize(new
            {
                snippet = new
                {
                    liveChatId = _output.ChannelId,
                    type = "textMessageEvent",
                    textMessageDetails = new { messageText = message }
                }
            }, JsonOptions);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/youtube/v3/liveChat/messages?part=snippet")
            {
                Content = new StringContent(body, TextEncoding.UTF8, "application/json")
            };
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"YouTube Chat send failed ({(int)response.StatusCode}): {await response.Content.ReadAsStringAsync(cancellationToken)}");
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("YouTubeLiveChatAdapter.SendAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Performs run for <see cref="YouTubeLiveChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding you tube live chat adapter workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RunAsync()
    {
    try
    {
            var delay = TimeSpan.FromSeconds(2);
            while (!_lifetime.IsCancellationRequested)
            {
                try
                {
                    Status = "connecting";
                    var url = new StringBuilder("https://www.googleapis.com/youtube/v3/liveChat/messages?part=id,snippet,authorDetails&maxResults=200&profileImageSize=64&liveChatId=")
                        .Append(Uri.EscapeDataString(_output.ChannelId));
                    if (!string.IsNullOrWhiteSpace(_pageToken)) url.Append("&pageToken=").Append(Uri.EscapeDataString(_pageToken));
                    using var response = await _http.GetAsync(url.ToString(), _lifetime.Token).ConfigureAwait(false);
                    var json = await response.Content.ReadAsStringAsync(_lifetime.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"YouTube Chat read failed ({(int)response.StatusCode}): {json}");
                    using var document = JsonDocument.Parse(json);
                    var root = document.RootElement;
                    _pageToken = root.TryGetProperty("nextPageToken", out var pageToken) ? pageToken.GetString() ?? string.Empty : _pageToken;
                    var interval = root.TryGetProperty("pollingIntervalMillis", out var polling) && polling.TryGetInt32(out var milliseconds)
                        ? Math.Clamp(milliseconds, 1000, 30000)
                        : 2000;
                    delay = TimeSpan.FromMilliseconds(interval);
                    if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                        foreach (var item in items.EnumerateArray()) PublishItem(item);
                    Status = "connected";
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    Status = "error: " + exception.Message;
                    delay = TimeSpan.FromSeconds(Math.Min(30, Math.Max(3, delay.TotalSeconds * 1.5)));
                }
                try { await Task.Delay(delay, _lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            Status = "stopped";
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("YouTubeLiveChatAdapter.RunAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Publishes item for <see cref="YouTubeLiveChatAdapter"/>, keeping the operation consistent with the state and invariants of the surrounding you tube live chat adapter workflow.
    /// </summary>
    /// <param name="item">Item value supplied to the you tube live chat adapter operation and used when producing its result.</param>
    private void PublishItem(JsonElement item)
    {
    try
    {
            var id = item.TryGetProperty("id", out var idProperty) ? idProperty.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(id) || !_seen.Add(id)) return;
            if (_seen.Count > 4000) _seen.Clear();
            if (!item.TryGetProperty("snippet", out var snippet)) return;
            var type = snippet.TryGetProperty("type", out var typeProperty) ? typeProperty.GetString() : string.Empty;
            if (!string.Equals(type, "textMessageEvent", StringComparison.OrdinalIgnoreCase)) return;
            var text = snippet.TryGetProperty("displayMessage", out var displayMessage) ? displayMessage.GetString() ?? string.Empty : string.Empty;
            var timestamp = DateTimeOffset.UtcNow;
            if (snippet.TryGetProperty("publishedAt", out var publishedAt)
                && DateTimeOffset.TryParse(publishedAt.GetString(), out var parsedTimestamp)) timestamp = parsedTimestamp;
            var author = item.TryGetProperty("authorDetails", out var details) ? details : default;
            var authorId = author.ValueKind == JsonValueKind.Object && author.TryGetProperty("channelId", out var channelId) ? channelId.GetString() ?? string.Empty : string.Empty;
            var authorName = author.ValueKind == JsonValueKind.Object && author.TryGetProperty("displayName", out var displayName) ? displayName.GetString() ?? "Viewer" : "Viewer";
            var avatar = author.ValueKind == JsonValueKind.Object && author.TryGetProperty("profileImageUrl", out var profileImage) ? profileImage.GetString() ?? string.Empty : string.Empty;
            _publish(new PlatformChatMessage(id, _output.OutputId, "YouTube", _output.ChannelId, authorId, authorName, avatar, text, timestamp));
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("YouTubeLiveChatAdapter.PublishItem failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="YouTubeLiveChatAdapter"/> and leaves the you tube live chat adapter workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
    try
    {
            _lifetime.Cancel();
            if (_runTask is not null) try { await _runTask.ConfigureAwait(false); } catch { }
            _http.Dispose();
            _lifetime.Dispose();
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("YouTubeLiveChatAdapter.DisposeAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
}

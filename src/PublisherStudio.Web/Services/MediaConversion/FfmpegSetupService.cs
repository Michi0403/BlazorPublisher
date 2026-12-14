using PublisherStudio.Services.OrganicPlugins;

namespace PublisherStudio.Services.MediaConversion;

/// <summary>Guides a person through FFmpeg setup on the PublisherStudio host.</summary>
public interface IFfmpegSetupService
{
    string Platform { get; }
    string InstallCommand { get; }
    bool CanAsk { get; }
    Task<string> AskAsync(bool streaming, CancellationToken cancellationToken);
}

/// <summary>Uses the approved Council link for advice. Never executes its response.</summary>
public sealed class FfmpegSetupService(
    IPublisherPlatformRuntimeService platform,
    ILocalGptConnectionService connection,
    IPublisherAiBridgeService council,
    ILogger<FfmpegSetupService> logger) : IFfmpegSetupService
{
    public string Platform { get; } = platform.HostPlatform switch
    {
        PublisherHostPlatformKind.Windows => "Windows",
        PublisherHostPlatformKind.MacOS => "macOS",
        PublisherHostPlatformKind.Linux => "Linux",
        _ => "Other"
    };

    public string InstallCommand { get; } = platform.HostPlatform switch
    {
        PublisherHostPlatformKind.Windows => "winget install --id Gyan.FFmpeg --exact --source winget",
        PublisherHostPlatformKind.MacOS => "brew install ffmpeg",
        PublisherHostPlatformKind.Linux => "sudo apt install ffmpeg",
        _ => string.Empty
    };

    public bool CanAsk => connection.State.IsConnected && connection.State.IsLinked && council.IsAvailable();

    public async Task<string> AskAsync(bool streaming, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!CanAsk) throw new InvalidOperationException("An approved LocalGPT Council connection is required.");
            var studio = streaming ? "Streaming Studio" : "Media Converter Studio";
            var setting = streaming
                ? "Streaming setup > Advanced > FFmpeg path accepts the full executable path. Apply the settings."
                : "PublisherStudio:FFmpegPath overrides PUBLISHERSTUDIO_FFMPEG. Both take the full executable path. Restart after changing them.";
            var response = await council.ChatAsync(new PublisherAiChatRequest
            {
                IncludeMemory = false,
                SaveToMemory = false,
                GenerateImplementationArtifact = false,
                MaxOutputTokens = 900,
                Prompt = $"Give short, manual instructions in {System.Globalization.CultureInfo.CurrentUICulture.Name} for setting up FFmpeg on the {Platform} host running PublisherStudio {studio}. " +
                    "Give advice only. Do not call tools, run commands, access files, install software, or change settings. " +
                    "Suggest trusted OS packages or https://ffmpeg.org/download.html. Explain how to check ffmpeg -version and ffmpeg -encoders and fix an outdated path. " +
                    setting + " Leave paths blank for automatic discovery. Then recheck in the app."
            }, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(response.Text)) throw new InvalidDataException("LocalGPT returned no instructions.");
            return response.Text;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("FFmpeg advice request canceled.");
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("FFmpeg advice request failed ({Kind}).", ex.GetType().Name);
            throw;
        }
    }
}

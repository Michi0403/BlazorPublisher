using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.MediaConversion;
using PublisherStudio.Services.OrganicPlugins;
using PublisherStudio.Services.Streaming.UseCases.Editor;

public class FfmpegGuidanceChecks : DispatchProxy
{
    private Func<string, object?[]?, object?> answer = null!;

    protected override object? Invoke(MethodInfo? method, object?[]? args) => answer(method!.Name, args);

    private static T Fake<T>(Func<string, object?[]?, object?> reply) where T : class
    {
        var proxy = DispatchProxy.Create<T, FfmpegGuidanceChecks>();
        ((FfmpegGuidanceChecks)(object)proxy).answer = reply;
        return proxy;
    }

    internal static async Task RunAsync(IServiceProvider? services = null)
    {
        if (services?.GetRequiredService<IFfmpegSetupService>().CanAsk == true)
            throw new Exception("A fresh profile offered a live Council request.");
        var state = new OrganicConnectionState();
        var link = Fake<ILocalGptConnectionService>((name, _) => name == "get_State" ? state : throw new Exception(name));
        var enabled = false;
        var sent = new List<PublisherAiChatRequest>();
        var council = Fake<IPublisherAiBridgeService>((name, args) =>
        {
            if (name == "IsAvailable") return enabled;
            if (name != "ChatAsync") throw new Exception(name);
            sent.Add((PublisherAiChatRequest)args![0]!);
            return Task.FromResult(new PublisherAiChatResponse { Text = "Check your installation." });
        });
        foreach (var (kind, command) in new[] {
            (PublisherHostPlatformKind.Windows, "winget install"),
            (PublisherHostPlatformKind.MacOS, "brew install"),
            (PublisherHostPlatformKind.Linux, "sudo apt install"),
            (PublisherHostPlatformKind.Other, string.Empty) })
        {
            var platform = Fake<IPublisherPlatformRuntimeService>((name, _) => name == "get_HostPlatform" ? kind : throw new Exception(name));
            var service = new FfmpegSetupService(platform, link, council, NullLogger<FfmpegSetupService>.Instance);
            if (!service.InstallCommand.StartsWith(command, StringComparison.Ordinal) ||
                (kind == PublisherHostPlatformKind.Other && service.InstallCommand.Length != 0)) throw new Exception("Wrong platform.");
            foreach (var (connected, linked, allowed) in new[] { (false,true,true), (true,false,true), (true,true,false) })
            {
                (state.IsConnected, state.IsLinked, enabled) = (connected, linked, allowed);
                if (service.CanAsk) throw new Exception("Unapproved help exposed.");
                try { await service.AskAsync(false, default); throw new Exception("Unapproved send."); }
                catch (InvalidOperationException) { }
            }
            state.IsConnected = state.IsLinked = enabled = true;
            try { await service.AskAsync(false, new CancellationToken(true)); throw new Exception("Canceled help sent."); }
            catch (OperationCanceledException) { }
            foreach (var streaming in new[] { false, true })
            {
                if (await service.AskAsync(streaming, default) != "Check your installation.") throw new Exception("Lost reply.");
                var request = sent.Last();
                if (request.IncludeMemory || request.SaveToMemory || request.GenerateImplementationArtifact ||
                    !request.Prompt.Contains(service.Platform) ||
                    !request.Prompt.Contains(streaming ? "Streaming setup" : "PUBLISHERSTUDIO_FFMPEG") ||
                    request.Prompt.Contains(AppContext.BaseDirectory)) throw new Exception("Incorrect help context.");
            }
        }
        if (sent.Count != 8) throw new Exception("Unexpected Council work.");

        var session = services?.GetRequiredService<StreamingSessionService>() ?? new StreamingSessionService(null!, null!);
        var changes = 0;
        void Observe()
        {
            if (++changes > 2) throw new Exception("Recursive program page update.");
            session.SetProgramPage(session.Snapshot.ProgramPageId!.Value);
        }
        session.Changed += Observe;
        try
        {
            var first = Guid.NewGuid();
            session.SetProgramPage(first);
            session.SetProgramPage(first);
            session.SetProgramPage(Guid.NewGuid());
            if (changes != 2) throw new Exception("A duplicate or missing page change.");
        }
        finally { session.Changed -= Observe; }
        Console.WriteLine("Passed FFmpeg platform guidance, Council consent, cancellation, routing and duplicate page notification checks.");
    }
}

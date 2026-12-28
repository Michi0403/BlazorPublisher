using System;
using System.IO;

namespace PublisherStudio;

/// <summary>Shares the Linux user profile between the setup console and application before dependency injection is available.</summary>
internal static class PublisherStudioUserFolders
{
    /// <summary>Resolves the installation base without requiring the Linux data directory to exist yet.</summary>
    /// <returns>The absolute XDG data home or its per-user default on Linux, and the original setup location elsewhere.</returns>
    internal static string ResolveLocalApplicationData()
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrWhiteSpace(data))
            {
                if (!Path.IsPathFullyQualified(data))
                    throw new InvalidOperationException("XDG_DATA_HOME must be absolute. Check the launcher environment.");
                return Path.GetFullPath(data);
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(home))
                throw new InvalidOperationException("No absolute Linux home directory is available.");
            return Path.Combine(home, ".local", "share");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"PublisherStudio could not resolve the user data location ({error.GetType().Name}).");
            throw;
        }
    }

    /// <summary>Gets the opt-in Linux FFmpeg location shared by setup and Media Converter.</summary>
    internal static string LinuxFfmpegPath => Path.Combine(ResolveLocalApplicationData(), "PublisherStudio", "Tools", "ffmpeg");

    /// <summary>Identifies a SteamOS installation, including a desktop launcher inside a Flatpak runtime.</summary>
    /// <returns>True when the host identifies itself as SteamOS or cannot be inspected safely.</returns>
    internal static bool KeepSystemReadOnly()
    {
        try
        {
            if (!OperatingSystem.IsLinux()) return false;
            foreach (var file in new[] { "/run/host/etc/os-release", "/etc/os-release" })
            {
                if (!File.Exists(file)) continue;
                foreach (var line in File.ReadLines(file))
                    if (line.StartsWith("ID=", StringComparison.Ordinal) &&
                        line[3..].Trim().Trim('"', (char)39).Equals("steamos", StringComparison.OrdinalIgnoreCase))
                        return true;
            }
            return File.Exists("/.flatpak-info");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"PublisherStudio could not identify the Linux host ({error.GetType().Name}).");
            return true;
        }
    }

    /// <summary>Prepares private Linux folders on first launch or setup. Existing permissions and contents are preserved.</summary>
    internal static void PrepareLinuxProfile()
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                return;

            const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            var root = Path.Combine(ResolveLocalApplicationData(), "PublisherStudio");
            Directory.CreateDirectory(root, owner);
            Directory.CreateDirectory(Path.Combine(root, "Configuration"), owner);
            Directory.CreateDirectory(Path.Combine(root, "runtime"), owner);
            Directory.CreateDirectory(Path.Combine(root, "Tools"), owner);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"PublisherStudio could not prepare its user directories ({error.GetType().Name}).");
            throw;
        }
    }
}

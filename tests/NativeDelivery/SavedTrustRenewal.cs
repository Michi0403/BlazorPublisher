using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.Logging.Abstractions;
using PublisherStudio.Services;
using PublisherStudio.Services.OrganicPlugins;

internal static class SavedTrustRenewal
{
    internal static async Task<int> RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        var root = Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar;
        var security = CreateService();
        var status = await security.GetStatusAsync();
        if (status.HasSecret || !Path.GetFullPath(status.SecretPath).StartsWith(root, StringComparison.Ordinal))
            throw new InvalidOperationException("The renewal fixture requires an empty, isolated signing identity.");

        var ticket = await security.CreatePairingTicketAsync(TimeSpan.FromMinutes(5));
        var file = JsonNode.Parse(await File.ReadAllTextAsync(status.SecretPath))!.AsObject();
        var seed = Convert.FromBase64String(file["MfaSeed"]!.GetValue<string>());
        Require(await security.EstablishTrustAsync(new OneWireTrustEstablishmentRequest
        {
            Ticket = ticket, MfaCode = Totp(seed), ValidForMinutes = 5
        }), "Fixture enrollment failed.");

        file = JsonNode.Parse(await File.ReadAllTextAsync(status.SecretPath))!.AsObject();
        var saved = file["TrustedPeers"]![0]!;
        saved["ValidUntilUtc"] = JsonValue.Create(DateTimeOffset.UtcNow.AddMinutes(-1));
        saved["MfaVerifiedUntilUtc"] = saved["ValidUntilUtc"]!.DeepClone();
        await File.WriteAllTextAsync(status.SecretPath, file.ToJsonString());

        security = CreateService();
        Require((await security.GetStatusAsync()).TrustedPeerCount == 0, "Expired MFA trust is inactive.");
        Require(!await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, "invalid", 43200) &&
            !await security.RenewTrustAsync(ticket.PeerId, new string('0', 64), Totp(seed), 43200),
            "Wrong MFA or fingerprint was accepted.");
        Require(await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, Totp(seed), 43200),
            "The expired binding could not be renewed from its saved keys.");

        security = CreateService();
        var renewed = (await security.GetTrustedPeersAsync()).Single();
        Require(renewed.ValidUntilUtc > DateTimeOffset.UtcNow.AddDays(29) &&
            renewed.ValidUntilUtc == renewed.MfaVerifiedUntilUtc &&
            renewed.Fingerprint == ticket.Fingerprint &&
            renewed.KeyAgreementPublicKey == ticket.KeyAgreementPublicKey &&
            renewed.SigningPublicKey == ticket.SigningPublicKey,
            "The original keys and both 30-day expiries must persist after a reload.");
        Require(await security.RevokeTrustAsync(ticket.PeerId) &&
            !await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, Totp(seed), 43200),
            "A revoked peer was restored through renewal.");

        CryptographicOperations.ZeroMemory(seed);
        Console.WriteLine("PASS expired saved-key renewal with current MFA, persistent 30-day trust, and refusal for wrong keys, invalid MFA or revocation.");
        return 0;
    }

    private static OrganicRuntimeSecurityService CreateService()
    {
        IPublisherPlatformRuntimeService platform = OperatingSystem.IsWindows()
            ? new WindowsPublisherPlatformRuntimeService(NullLogger<WindowsPublisherPlatformRuntimeService>.Instance)
            : new UnixPublisherPlatformRuntimeService(NullLogger<UnixPublisherPlatformRuntimeService>.Instance);
        return new OrganicRuntimeSecurityService(platform, NullLogger<OrganicRuntimeSecurityService>.Instance);
    }

    internal static string Totp(byte[] seed)
    {
        Span<byte> time = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(time, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var digest = HMACSHA1.HashData(seed, time);
        var offset = digest[^1] & 15;
        var value = BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(offset)) & 0x7fffffff;
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}

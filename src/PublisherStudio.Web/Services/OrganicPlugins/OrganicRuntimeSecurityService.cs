using LocalGPT.WireProtocol;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>
/// Owns the runtime-generated PublisherStudio 1-Wire identity. Private keys and the MFA seed are created only at runtime,
/// are never compiled into the application, and can be discarded from the frontend to reset every trusted link.
/// </summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="platform">Publisher platform runtime service dependency used by the organic runtime security workflow to provide the corresponding application capability.</param>
public sealed class OrganicRuntimeSecurityService(
    IPublisherPlatformRuntimeService platform,
    ILogger<OrganicRuntimeSecurityService> logger) : IOrganicRuntimeSecurityService
{
    /// <summary>
    /// Defines the schema version constant used by <see cref="OrganicRuntimeSecurityService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const int SchemaVersion = 1;
    /// <summary>
    /// Defines the totp period seconds constant used by <see cref="OrganicRuntimeSecurityService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const int TotpPeriodSeconds = 30;
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to gate state owned by <see cref="OrganicRuntimeSecurityService"/>.
    /// </summary>
    private readonly SemaphoreSlim gate = new(1, 1);
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="OrganicRuntimeSecurityService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };
    /// <summary>
    /// Stores the internal cached state used by <see cref="OrganicRuntimeSecurityService"/> while executing its surrounding workflow.
    /// </summary>
    private RuntimeSecretFile? cached;
    /// <summary>
    /// Stores the internal resolved path state used by <see cref="OrganicRuntimeSecurityService"/> while executing its surrounding workflow.
    /// </summary>
    private string? resolvedPath;

    /// <summary>
    /// Retrieves status as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The one wire runtime security status produced by the operation.</returns>
    public async Task<OneWireRuntimeSecurityStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            return file is null
                ? new OneWireRuntimeSecurityStatus
                {
                    HasSecret = false,
                    SecretPath = ResolveSecretPath(),
                    Warning = "No runtime 1-Wire secret exists. Connections remain discoverable, but encrypted trusted transport is unavailable until the user creates one."
                }
                : CreateStatus(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            logger.LogError(ex, "Could not read the PublisherStudio runtime 1-Wire security status.");
            return new OneWireRuntimeSecurityStatus { HasSecret = false, SecretPath = ResolveSecretPath(), Warning = ex.Message };
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Ensures created as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task EnsureCreatedAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await LoadCoreAsync(createWhenMissing: true, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            logger.LogError(ex, "Could not create the PublisherStudio runtime 1-Wire secret.");
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Performs regenerate as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task RegenerateAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var previous = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            var replacement = CreateSecret(previous?.CreatedUtc ?? DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
            await PersistCoreAsync(replacement, cancellationToken).ConfigureAwait(false);
            cached = replacement;
            logger.LogWarning("Regenerated the PublisherStudio runtime 1-Wire secret. All previously trusted peers are intentionally invalidated.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            logger.LogError(ex, "Could not regenerate the PublisherStudio runtime 1-Wire secret.");
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Performs delete as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = ResolveSecretPath();
            if (File.Exists(path)) File.Delete(path);
            cached = null;
            logger.LogWarning("Deleted the PublisherStudio runtime 1-Wire secret. The local identity and every trusted peer binding were reset.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not delete the PublisherStudio runtime 1-Wire secret.");
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Retrieves public descriptor as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The one wire security descriptor produced by the operation.</returns>
    public async Task<OneWireSecurityDescriptor> GetPublicDescriptorAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            return file is null ? new OneWireSecurityDescriptor() : CreatePublicDescriptor(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            logger.LogWarning(ex, "Could not expose the PublisherStudio public 1-Wire security descriptor.");
            return new OneWireSecurityDescriptor();
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Creates pairing ticket as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="lifetime">Lifetime value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The one wire pairing ticket produced by the operation.</returns>
    public async Task<OneWirePairingTicket> CreatePairingTicketAsync(TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: true, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The runtime security file could not be created.");
            var descriptor = CreatePublicDescriptor(file);
            var ticket = new OneWirePairingTicket
            {
                PeerId = $"publisherstudio:{Environment.MachineName}",
                DisplayName = "PublisherStudio",
                Application = "PublisherStudio",
                ProtocolVersion = OneWireProtocol.Version,
                KeyId = descriptor.KeyId,
                Fingerprint = descriptor.Fingerprint,
                KeyAgreementPublicKey = descriptor.KeyAgreementPublicKey,
                SigningPublicKey = descriptor.SigningPublicKey,
                CreatedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.Add(Clamp(lifetime, TimeSpan.FromMinutes(2), TimeSpan.FromDays(1))),
                Nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            };
            using var signing = ECDsa.Create();
            signing.ImportPkcs8PrivateKey(Convert.FromBase64String(file.SigningPrivateKey), out _);
            ticket.Signature = Convert.ToBase64String(signing.SignData(BuildTicketBytes(ticket), HashAlgorithmName.SHA256));
            logger.LogInformation("Created a PublisherStudio 1-Wire public pairing ticket valid until {ExpiresUtc}.", ticket.ExpiresUtc);
            return ticket;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            logger.LogError(ex, "Could not create a PublisherStudio 1-Wire pairing ticket.");
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Retrieves otp auth URI as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    public async Task<string> GetOtpAuthUriAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: true, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The runtime security file could not be created.");
            var label = Uri.EscapeDataString($"PublisherStudio:{Environment.MachineName}");
            var issuer = Uri.EscapeDataString("PublisherStudio 1-Wire");
            return $"otpauth://totp/{label}?secret={Base32Encode(Convert.FromBase64String(file.MfaSeed))}&issuer={issuer}&algorithm=SHA1&digits=6&period={TotpPeriodSeconds}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            logger.LogError(ex, "Could not create the PublisherStudio 1-Wire Authenticator URI.");
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Performs establish trust as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public async Task<bool> EstablishTrustAsync(OneWireTrustEstablishmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: true, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The runtime security file could not be created.");
            ValidatePairingTicket(request.Ticket);
            if (!VerifyTotp(file.MfaSeed, request.MfaCode))
            {
                logger.LogWarning("Rejected a PublisherStudio 1-Wire trust request for peer {PeerId}: the local MFA code was invalid.", request.Ticket.PeerId);
                return false;
            }

            var validity = TimeSpan.FromMinutes(Math.Clamp(request.ValidForMinutes, 5, 525600));
            var trusted = new OneWireTrustedPeerDescriptor
            {
                PeerId = request.Ticket.PeerId,
                DisplayName = request.Ticket.DisplayName,
                Fingerprint = request.Ticket.Fingerprint,
                KeyAgreementPublicKey = request.Ticket.KeyAgreementPublicKey,
                SigningPublicKey = request.Ticket.SigningPublicKey,
                TrustLevel = OneWireTrustLevel.MfaVerified,
                TrustedUtc = DateTimeOffset.UtcNow,
                ValidUntilUtc = DateTimeOffset.UtcNow.Add(validity),
                MfaVerifiedUntilUtc = DateTimeOffset.UtcNow.Add(validity)
            };
            file.TrustedPeers.RemoveAll(peer => string.Equals(peer.PeerId, trusted.PeerId, StringComparison.OrdinalIgnoreCase));
            file.TrustedPeers.Add(trusted);
            await PersistCoreAsync(file, cancellationToken).ConfigureAwait(false);
            cached = file;
            logger.LogInformation("Established MFA-verified PublisherStudio 1-Wire trust for peer {PeerId} until {ValidUntilUtc}.", trusted.PeerId, trusted.ValidUntilUtc);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException or InvalidDataException)
        {
            logger.LogError(ex, "Could not establish PublisherStudio 1-Wire trust for peer {PeerId}.", request.Ticket?.PeerId);
            throw;
        }
        finally { gate.Release(); }
    }

    /// <inheritdoc />
    public async Task<bool> RenewTrustAsync(string peerId, string fingerprint, string mfaCode, int validForMinutes, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(peerId);
            ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
                if (file is null)
                    return false;

                var index = file.TrustedPeers.FindIndex(peer => peer.TrustLevel == OneWireTrustLevel.MfaVerified &&
                    string.Equals(peer.PeerId, peerId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(peer.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase));
                if (index < 0 || !VerifyTotp(file.MfaSeed, mfaCode))
                    return false;

                const int minimum = 5;
                const int maximum = 525600;
                if (validForMinutes < minimum || validForMinutes > maximum)
                    throw new ArgumentOutOfRangeException(nameof(validForMinutes), $"Trust validity must be between {minimum} and {maximum} minutes.");

                var renewed = CloneTrustedPeer(file.TrustedPeers[index]);
                var expiry = DateTimeOffset.UtcNow.AddMinutes(validForMinutes);
                renewed.ValidUntilUtc = expiry;
                renewed.MfaVerifiedUntilUtc = expiry;
                file.TrustedPeers[index] = renewed;
                try
                {
                    await PersistCoreAsync(file, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    cached = null;
                    throw;
                }

                logger.LogInformation("Renewed MFA-verified PublisherStudio 1-Wire trust for peer {PeerId} until {ValidUntilUtc}.", peerId, expiry);
                return true;
            }
            finally
            {
                gate.Release();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OrganicRuntimeSecurityService.RenewTrustAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs revoke trust as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public async Task<bool> RevokeTrustAsync(string peerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(peerId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            if (file is null) return false;
            var removed = file.TrustedPeers.RemoveAll(peer => string.Equals(peer.PeerId, peerId, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                await PersistCoreAsync(file, cancellationToken).ConfigureAwait(false);
                cached = file;
                logger.LogWarning("Revoked PublisherStudio 1-Wire trust for peer {PeerId}.", peerId);
            }
            return removed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            logger.LogError(ex, "Could not revoke PublisherStudio 1-Wire trust for peer {PeerId}.", peerId);
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Retrieves trusted peers as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<OneWireTrustedPeerDescriptor>> GetTrustedPeersAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            return file?.TrustedPeers.Select(CloneTrustedPeer).OrderBy(peer => peer.DisplayName).ToList() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            logger.LogWarning(ex, "Could not read PublisherStudio trusted 1-Wire peers.");
            return [];
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Performs protect outgoing as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task ProtectOutgoingAsync(OrganicWireEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false);
            var peer = file?.TrustedPeers.FirstOrDefault(candidate => IsCurrentTrust(candidate, envelope.TargetPeerId));
            if (file is null || peer is null || IsSecurityBootstrap(envelope.MessageType)) return;

            var sensitive = new OneWireSensitivePayload
            {
                Properties = envelope.Properties,
                InteractionValueJson = envelope.InteractionValueJson,
                InteractionValueContentType = envelope.InteractionValueContentType,
                WorkflowJson = envelope.WorkflowJson
            };
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(sensitive, jsonOptions);
            var key = DerivePeerKey(file, peer, envelope.SourcePeerId, envelope.TargetPeerId);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Encrypt(nonce, plaintext, ciphertext, tag, BuildAssociatedData(envelope));

            envelope.Properties = null;
            envelope.InteractionValueJson = null;
            envelope.WorkflowJson = string.Empty;
            envelope.EncryptedPayload = Convert.ToBase64String(ciphertext);
            envelope.EncryptionNonce = Convert.ToBase64String(nonce);
            envelope.AuthenticationTag = Convert.ToBase64String(tag);
            envelope.SecurityMode = OneWireSecurityMode.EncryptedAndSigned;
            envelope.SecurityKeyId = file.KeyId;
            using var signing = ECDsa.Create();
            signing.ImportPkcs8PrivateKey(Convert.FromBase64String(file.SigningPrivateKey), out _);
            envelope.Signature = Convert.ToBase64String(signing.SignData(BuildSignatureBytes(envelope), HashAlgorithmName.SHA256));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            logger.LogError(ex, "Could not protect outgoing PublisherStudio 1-Wire message {MessageId} for {PeerId}.", envelope.MessageId, envelope.TargetPeerId);
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Performs unprotect incoming as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task UnprotectIncomingAsync(OrganicWireEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.SecurityMode == OneWireSecurityMode.None) return;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await LoadCoreAsync(createWhenMissing: false, cancellationToken).ConfigureAwait(false)
                ?? throw new CryptographicException("A secured 1-Wire message arrived before the local runtime secret was created.");
            var peer = file.TrustedPeers.FirstOrDefault(candidate => IsCurrentTrust(candidate, envelope.SourcePeerId))
                ?? throw new CryptographicException("The secured 1-Wire message came from an untrusted or expired peer.");
            using var verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(peer.SigningPublicKey), out _);
            if (string.IsNullOrWhiteSpace(envelope.Signature) || !verifier.VerifyData(BuildSignatureBytes(envelope), Convert.FromBase64String(envelope.Signature), HashAlgorithmName.SHA256))
                throw new CryptographicException("The 1-Wire signature is invalid.");
            if (envelope.SecurityMode != OneWireSecurityMode.EncryptedAndSigned) return;

            var ciphertext = Convert.FromBase64String(envelope.EncryptedPayload ?? throw new CryptographicException("EncryptedPayload is missing."));
            var nonce = Convert.FromBase64String(envelope.EncryptionNonce ?? throw new CryptographicException("EncryptionNonce is missing."));
            var tag = Convert.FromBase64String(envelope.AuthenticationTag ?? throw new CryptographicException("AuthenticationTag is missing."));
            var plaintext = new byte[ciphertext.Length];
            var key = DerivePeerKey(file, peer, envelope.SourcePeerId, envelope.TargetPeerId);
            using (var aes = new AesGcm(key, tag.Length))
                aes.Decrypt(nonce, ciphertext, tag, plaintext, BuildAssociatedData(envelope));
            var sensitive = JsonSerializer.Deserialize<OneWireSensitivePayload>(plaintext, jsonOptions)
                ?? throw new JsonException("The decrypted 1-Wire payload is empty.");
            envelope.Properties = sensitive.Properties;
            envelope.InteractionValueJson = sensitive.InteractionValueJson;
            envelope.InteractionValueContentType = sensitive.InteractionValueContentType;
            envelope.WorkflowJson = sensitive.WorkflowJson;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            logger.LogError(ex, "Could not verify or decrypt incoming PublisherStudio 1-Wire message {MessageId} from {PeerId}.", envelope.MessageId, envelope.SourcePeerId);
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Loads core as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="createWhenMissing">Value indicating whether create when missing should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime secret file produced by the operation.</returns>
    private async Task<RuntimeSecretFile?> LoadCoreAsync(bool createWhenMissing, CancellationToken cancellationToken)
    {
    try
    {
            if (cached is not null) return cached;
            var path = ResolveSecretPath();
            if (!File.Exists(path))
            {
                if (!createWhenMissing) return null;
                var created = CreateSecret(DateTimeOffset.UtcNow, null);
                await PersistCoreAsync(created, cancellationToken).ConfigureAwait(false);
                cached = created;
                logger.LogInformation("Created the PublisherStudio runtime 1-Wire secret at {SecretPath}.", path);
                return created;
            }
            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var file = JsonSerializer.Deserialize<RuntimeSecretFile>(json, jsonOptions)
                ?? throw new JsonException("The PublisherStudio 1-Wire secret file is empty.");
            ValidateSecret(file);
            cached = file;
            return file;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(LoadCoreAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(LoadCoreAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Persists core as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="file">File value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PersistCoreAsync(RuntimeSecretFile file, CancellationToken cancellationToken)
    {
    try
    {
            ValidateSecret(file);
            var path = ResolveSecretPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(file, jsonOptions), cancellationToken).ConfigureAwait(false);
            TryRestrictSecretPermissions(temporary);
            File.Move(temporary, path, overwrite: true);
            TryRestrictSecretPermissions(path);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(PersistCoreAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(PersistCoreAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Attempts to restrict secret permissions as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the organic runtime security operation and used when producing its result.</param>
    private void TryRestrictSecretPermissions(string path)
    {
        try
        {
            platform.RestrictSecretFilePermissions(path, logger);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not apply host-specific secret file permissions.");
            throw;
        }
    }

    /// <summary>
    /// Resolves secret path as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveSecretPath()
    {
    try
    {
            if (!string.IsNullOrWhiteSpace(resolvedPath)) return resolvedPath;
            var portable = Path.Combine(AppContext.BaseDirectory, "security", "onewire-secret.json");
            var preferred = PublisherApplicationDataPaths.ResolveUserPath(
                "OrganicPlugins", "Security", "onewire-secret.json");
            // Stable per-user identity wins if both locations exist. The previous
            // portable-first selection could resurrect an obsolete identity after a
            // reinstall, invalidating MFA and reciprocal trust unexpectedly.
            if (File.Exists(preferred))
            {
                if (!CanWriteDirectory(Path.GetDirectoryName(preferred)!))
                    throw new UnauthorizedAccessException("The existing persistent PublisherStudio 1-Wire identity is not writable; refusing to replace it.");
                if (File.Exists(portable))
                    logger.LogWarning("Both persistent and portable PublisherStudio 1-Wire identities exist. Keeping the persistent user identity; the portable file was not modified.");
                return resolvedPath = preferred;
            }
            if (File.Exists(portable))
            {
                // Carry an older portable identity into durable per-user storage without
                // rotating its keys, MFA seed or peer trust. Never overwrite an identity.
                if (CanWriteDirectory(Path.GetDirectoryName(preferred)!))
                {
                    var migrationFile = preferred + ".migration-" + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.Copy(portable, migrationFile, overwrite: false);
                        TryRestrictSecretPermissions(migrationFile);
                        if (!File.Exists(preferred))
                            File.Move(migrationFile, preferred);
                        TryRestrictSecretPermissions(preferred);
                        logger.LogInformation("Preserved the existing PublisherStudio 1-Wire identity in durable per-user storage. The portable original was not modified.");
                        return resolvedPath = preferred;
                    }
                    finally
                    {
                        if (File.Exists(migrationFile)) File.Delete(migrationFile);
                    }
                }
                if (!CanWriteDirectory(Path.GetDirectoryName(portable)!))
                    throw new UnauthorizedAccessException("The existing portable PublisherStudio 1-Wire identity is not writable; refusing to replace it.");
                logger.LogWarning("Persistent user storage is unavailable; preserving the existing portable PublisherStudio 1-Wire identity at {SecretPath}.", portable);
                return resolvedPath = portable;
            }
            if (CanWriteDirectory(Path.GetDirectoryName(preferred)!))
                return resolvedPath = preferred;

            if (CanWriteDirectory(Path.GetDirectoryName(portable)!))
            {
                logger.LogWarning("The PublisherStudio per-user data directory is not writable; falling back to the portable program directory for the runtime 1-Wire secret: {SecretPath}.", portable);
                return resolvedPath = portable;
            }

            throw new UnauthorizedAccessException("PublisherStudio cannot create a writable runtime 1-Wire secret directory in either per-user application data or the portable program directory.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ResolveSecretPath)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ResolveSecretPath)} failed.");
        throw;
    }
}

    /// <summary>
    /// Determines whether write directory as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="directory">Directory value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool CanWriteDirectory(string directory)
    {
    try
    {
            try
            {
                Directory.CreateDirectory(directory);
                var test = Path.Combine(directory, $".write-test-{Guid.NewGuid():N}");
                File.WriteAllBytes(test, []);
                File.Delete(test);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CanWriteDirectory)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CanWriteDirectory)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates secret as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="createdUtc">Created utc value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="rotatedUtc">Rotated utc value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The runtime secret file produced by the operation.</returns>
    private RuntimeSecretFile CreateSecret(DateTimeOffset createdUtc, DateTimeOffset? rotatedUtc)
    {
    try
    {
            using var agreement = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            using var signing = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var agreementPublic = agreement.ExportSubjectPublicKeyInfo();
            var signingPublic = signing.ExportSubjectPublicKeyInfo();
            var fingerprint = Convert.ToHexString(SHA256.HashData([.. agreementPublic, .. signingPublic]));
            return new RuntimeSecretFile
            {
                SchemaVersion = SchemaVersion,
                PeerId = $"publisherstudio:{Environment.MachineName}",
                CreatedUtc = createdUtc,
                RotatedUtc = rotatedUtc,
                RootSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                KeyAgreementPrivateKey = Convert.ToBase64String(agreement.ExportPkcs8PrivateKey()),
                KeyAgreementPublicKey = Convert.ToBase64String(agreementPublic),
                SigningPrivateKey = Convert.ToBase64String(signing.ExportPkcs8PrivateKey()),
                SigningPublicKey = Convert.ToBase64String(signingPublic),
                MfaSeed = Convert.ToBase64String(RandomNumberGenerator.GetBytes(20)),
                KeyId = fingerprint[..16],
                Fingerprint = fingerprint
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreateSecret)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreateSecret)} failed.");
        throw;
    }
}

    /// <summary>
    /// Validates secret as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="file">File value supplied to the organic runtime security operation and used when producing its result.</param>
    private void ValidateSecret(RuntimeSecretFile file)
    {
    try
    {
            if (file.SchemaVersion != SchemaVersion || string.IsNullOrWhiteSpace(file.RootSecret) ||
                string.IsNullOrWhiteSpace(file.KeyAgreementPrivateKey) || string.IsNullOrWhiteSpace(file.SigningPrivateKey) ||
                string.IsNullOrWhiteSpace(file.MfaSeed) || string.IsNullOrWhiteSpace(file.Fingerprint))
                throw new CryptographicException("The runtime 1-Wire secret file is incomplete or uses an unsupported schema.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ValidateSecret)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ValidateSecret)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates status as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="file">File value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The one wire runtime security status produced by the operation.</returns>
    private OneWireRuntimeSecurityStatus CreateStatus(RuntimeSecretFile file) {
    try
    {
        return new()
    {
        HasSecret = true,
        SecretPath = ResolveSecretPath(),
        KeyId = file.KeyId,
        Fingerprint = file.Fingerprint,
        CreatedUtc = file.CreatedUtc,
        RotatedUtc = file.RotatedUtc,
        TrustedPeerCount = file.TrustedPeers.Count(peer => IsCurrentTrust(peer, peer.PeerId)),
        MfaEnrolled = !string.IsNullOrWhiteSpace(file.MfaSeed)
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreateStatus)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreateStatus)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates public descriptor as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="file">File value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The one wire security descriptor produced by the operation.</returns>
    private OneWireSecurityDescriptor CreatePublicDescriptor(RuntimeSecretFile file) {
    try
    {
        return new()
    {
        HasRuntimeSecret = true,
        KeyId = file.KeyId,
        Fingerprint = file.Fingerprint,
        KeyAgreementPublicKey = file.KeyAgreementPublicKey,
        SigningPublicKey = file.SigningPublicKey
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreatePublicDescriptor)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CreatePublicDescriptor)} failed.");
        throw;
    }
}

    /// <summary>
    /// Validates pairing ticket as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="ticket">Ticket value supplied to the organic runtime security operation and used when producing its result.</param>
    private void ValidatePairingTicket(OneWirePairingTicket ticket)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(ticket);
            if (!string.Equals(ticket.Scheme, "onewire-pair-v1", StringComparison.Ordinal) || ticket.ExpiresUtc <= DateTimeOffset.UtcNow ||
                string.IsNullOrWhiteSpace(ticket.PeerId) || string.IsNullOrWhiteSpace(ticket.KeyAgreementPublicKey) ||
                string.IsNullOrWhiteSpace(ticket.SigningPublicKey) || string.IsNullOrWhiteSpace(ticket.Signature))
                throw new InvalidDataException("The 1-Wire pairing ticket is incomplete or expired.");
            var agreement = Convert.FromBase64String(ticket.KeyAgreementPublicKey);
            var signing = Convert.FromBase64String(ticket.SigningPublicKey);
            var expectedFingerprint = Convert.ToHexString(SHA256.HashData([.. agreement, .. signing]));
            if (!string.Equals(expectedFingerprint, ticket.Fingerprint, StringComparison.OrdinalIgnoreCase))
                throw new CryptographicException("The pairing-ticket fingerprint does not match its public keys.");
            using var verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(signing, out _);
            if (!verifier.VerifyData(BuildTicketBytes(ticket), Convert.FromBase64String(ticket.Signature), HashAlgorithmName.SHA256))
                throw new CryptographicException("The pairing ticket signature is invalid.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ValidatePairingTicket)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(ValidatePairingTicket)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds ticket bytes as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="ticket">Ticket value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The byte produced by the operation.</returns>
    private byte[] BuildTicketBytes(OneWirePairingTicket ticket) {
    try
    {
        return JsonSerializer.SerializeToUtf8Bytes(new
    {
        ticket.Scheme, ticket.PeerId, ticket.DisplayName, ticket.Application, ticket.ProtocolVersion, ticket.KeyId,
        ticket.Fingerprint, ticket.KeyAgreementPublicKey, ticket.SigningPublicKey, ticket.CreatedUtc, ticket.ExpiresUtc, ticket.Nonce
    });
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildTicketBytes)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildTicketBytes)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds signature bytes as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The byte produced by the operation.</returns>
    private byte[] BuildSignatureBytes(OrganicWireEnvelope envelope) {
    try
    {
        return JsonSerializer.SerializeToUtf8Bytes(new
    {
        envelope.ProtocolVersion, envelope.MessageId, envelope.CorrelationId, envelope.ReplyToMessageId, envelope.MessageType,
        envelope.SourcePeerId, envelope.TargetPeerId, envelope.CreatedUtc, envelope.ExpiresUtc, envelope.Sequence,
        envelope.ExecutionMode, envelope.Controller, envelope.Method, envelope.Route, envelope.CapabilityKey,
        Organs = envelope.Organs.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
        Skills = envelope.Skills.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
        envelope.EncryptedPayload, envelope.SecurityMode, envelope.SecurityKeyId, envelope.EncryptionNonce,
        envelope.AuthenticationTag, envelope.UserConfirmed, envelope.ApprovalMode, envelope.WorkOrderKey, envelope.NotBeforeUtc,
        envelope.RequiresHumanInteractionOnTargetSystem, envelope.RequiresAutomatedInteractionOnTargetSystem, envelope.InteractionKind
    });
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildSignatureBytes)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildSignatureBytes)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds associated data as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The byte produced by the operation.</returns>
    private byte[] BuildAssociatedData(OrganicWireEnvelope envelope) {
    try
    {
        return Encoding.UTF8.GetBytes(
        $"{envelope.ProtocolVersion}|{envelope.MessageId:N}|{envelope.CorrelationId:N}|{envelope.SourcePeerId}|{envelope.TargetPeerId}|{envelope.MessageType}|{envelope.CapabilityKey}");
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildAssociatedData)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(BuildAssociatedData)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs derive peer key as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="file">File value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="peer">Peer value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="sourcePeerId">Identifier of the source peer to use for this operation.</param>
    /// <param name="targetPeerId">Identifier of the target peer to use for this operation.</param>
    /// <returns>The byte produced by the operation.</returns>
    private byte[] DerivePeerKey(RuntimeSecretFile file, OneWireTrustedPeerDescriptor peer, string sourcePeerId, string targetPeerId)
    {
    try
    {
            using var local = ECDiffieHellman.Create();
            local.ImportPkcs8PrivateKey(Convert.FromBase64String(file.KeyAgreementPrivateKey), out _);
            using var remote = ECDiffieHellman.Create();
            remote.ImportSubjectPublicKeyInfo(Convert.FromBase64String(peer.KeyAgreementPublicKey), out _);
            var shared = local.DeriveKeyMaterial(remote.PublicKey);
            var orderedPeers = new[] { sourcePeerId, targetPeerId }
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var orderedFingerprints = new[] { file.Fingerprint, peer.Fingerprint }
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var context = $"LocalGPT-Organic-OneWire-v2.1|{string.Join("|", orderedPeers)}|{string.Join("|", orderedFingerprints)}";
            var salt = SHA256.HashData(Encoding.UTF8.GetBytes("LocalGPT-Organic-OneWire-HKDF-SHA256-v1|" + string.Join("|", orderedFingerprints)));
            return HkdfSha256(shared, salt, Encoding.UTF8.GetBytes(context), 32);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(DerivePeerKey)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(DerivePeerKey)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs hkdf SHA-256 as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="inputKeyMaterial">Input key material value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="salt">Salt value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="info">Info value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="outputLength">Output length value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The byte produced by the operation.</returns>
    private byte[] HkdfSha256(ReadOnlySpan<byte> inputKeyMaterial, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info, int outputLength)
    {
    try
    {
            if (outputLength <= 0 || outputLength > 255 * 32) throw new ArgumentOutOfRangeException(nameof(outputLength));
            byte[] pseudoRandomKey;
            using (var extract = new HMACSHA256(salt.ToArray()))
                pseudoRandomKey = extract.ComputeHash(inputKeyMaterial.ToArray());

            var output = new byte[outputLength];
            var previous = Array.Empty<byte>();
            var written = 0;
            byte counter = 1;
            using var expand = new HMACSHA256(pseudoRandomKey);
            while (written < outputLength)
            {
                var blockInput = new byte[previous.Length + info.Length + 1];
                previous.CopyTo(blockInput, 0);
                info.CopyTo(blockInput.AsSpan(previous.Length));
                blockInput[^1] = counter++;
                previous = expand.ComputeHash(blockInput);
                var count = Math.Min(previous.Length, outputLength - written);
                previous.AsSpan(0, count).CopyTo(output.AsSpan(written));
                written += count;
            }
            CryptographicOperations.ZeroMemory(pseudoRandomKey);
            CryptographicOperations.ZeroMemory(previous);
            return output;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(HkdfSha256)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(HkdfSha256)} failed.");
        throw;
    }
}

    /// <summary>
    /// Verifies totp as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="seedBase64">Seed base64 value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="code">Code value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool VerifyTotp(string seedBase64, string code)
    {
    try
    {
            var normalized = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
            if (normalized.Length != 6) return false;
            var seed = Convert.FromBase64String(seedBase64);
            var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / TotpPeriodSeconds;
            for (var offset = -1; offset <= 1; offset++)
            {
                var bytes = BitConverter.GetBytes(counter + offset);
                if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
                using var hmac = new HMACSHA1(seed);
                var hash = hmac.ComputeHash(bytes);
                var index = hash[^1] & 0x0F;
                var binary = ((hash[index] & 0x7F) << 24) | (hash[index + 1] << 16) | (hash[index + 2] << 8) | hash[index + 3];
                var expected = (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(normalized))) return true;
            }
            return false;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(VerifyTotp)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(VerifyTotp)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs base32 encode as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="data">Data value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Base32Encode(ReadOnlySpan<byte> data)
    {
    try
    {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var output = new StringBuilder((data.Length * 8 + 4) / 5);
            var buffer = 0;
            var bits = 0;
            foreach (var value in data)
            {
                buffer = (buffer << 8) | value;
                bits += 8;
                while (bits >= 5)
                {
                    output.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }
            if (bits > 0) output.Append(alphabet[(buffer << (5 - bits)) & 31]);
            return output.ToString();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(Base32Encode)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(Base32Encode)} failed.");
        throw;
    }
}

    /// <summary>
    /// Determines whether current trust as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="peer">Peer value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsCurrentTrust(OneWireTrustedPeerDescriptor peer, string peerId) {
    try
    {
        return string.Equals(peer.PeerId, peerId, StringComparison.OrdinalIgnoreCase) &&
        peer.TrustLevel >= OneWireTrustLevel.MfaVerified &&
        (peer.ValidUntilUtc is null || peer.ValidUntilUtc > DateTimeOffset.UtcNow) &&
        (peer.MfaVerifiedUntilUtc is null || peer.MfaVerifiedUntilUtc > DateTimeOffset.UtcNow);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(IsCurrentTrust)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(IsCurrentTrust)} failed.");
        throw;
    }
}

    /// <summary>
    /// Determines whether security bootstrap as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="type">Type value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsSecurityBootstrap(OrganicWireMessageType type) {
    try
    {
        return type is
        OrganicWireMessageType.Hello or OrganicWireMessageType.HelloAck or OrganicWireMessageType.LinkRequest or OrganicWireMessageType.LinkStatus or
        OrganicWireMessageType.SecurityProfileRequest or OrganicWireMessageType.SecurityProfileResponse or OrganicWireMessageType.MfaChallenge or
        OrganicWireMessageType.MfaProof or OrganicWireMessageType.TrustEstablished or OrganicWireMessageType.TrustRevoked;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(IsSecurityBootstrap)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(IsSecurityBootstrap)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clamp as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="minimum">Minimum value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <param name="maximum">Maximum value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The time span produced by the operation.</returns>
    private TimeSpan Clamp(TimeSpan value, TimeSpan minimum, TimeSpan maximum) {
    try
    {
        return value < minimum ? minimum : value > maximum ? maximum : value;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(Clamp)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(Clamp)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clone trusted peer as part of the organic runtime security service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="peer">Peer value supplied to the organic runtime security operation and used when producing its result.</param>
    /// <returns>The one wire trusted peer descriptor produced by the operation.</returns>
    private OneWireTrustedPeerDescriptor CloneTrustedPeer(OneWireTrustedPeerDescriptor peer) {
    try
    {
        return new()
    {
        PeerId = peer.PeerId, DisplayName = peer.DisplayName, Fingerprint = peer.Fingerprint,
        KeyAgreementPublicKey = peer.KeyAgreementPublicKey, SigningPublicKey = peer.SigningPublicKey,
        TrustLevel = peer.TrustLevel, TrustedUtc = peer.TrustedUtc, ValidUntilUtc = peer.ValidUntilUtc,
        MfaVerifiedUntilUtc = peer.MfaVerifiedUntilUtc
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CloneTrustedPeer)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OrganicRuntimeSecurityService)}.{nameof(CloneTrustedPeer)} failed.");
        throw;
    }
}

    /// <summary>
    /// Represents a runtime secret file helper type nested within <see cref="OrganicRuntimeSecurityService"/>, grouping the state or behavior used only by that containing workflow.
    /// </summary>
    private sealed class RuntimeSecretFile
    {
        /// <summary>
        /// Gets or sets the schema version value that forms part of the runtime secret file state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The schema version value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public int SchemaVersion { get; set; }
        /// <summary>
        /// Gets or sets the stable peer identifier used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The peer identifier value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string PeerId { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the created UTC associated with this runtime secret file state, using the time semantics implied by the member name.
        /// </summary>
        /// <value>The created UTC value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public DateTimeOffset CreatedUtc { get; set; }
        /// <summary>
        /// Gets or sets the rotated UTC associated with this runtime secret file state, using the time semantics implied by the member name.
        /// </summary>
        /// <value>The rotated UTC value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public DateTimeOffset? RotatedUtc { get; set; }
        /// <summary>
        /// Gets or sets the root secret value that forms part of the runtime secret file state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The root secret value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string RootSecret { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable key identifier used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The key identifier value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string KeyId { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the fingerprint value that forms part of the runtime secret file state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The fingerprint value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string Fingerprint { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable key agreement private key used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The key agreement private key value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string KeyAgreementPrivateKey { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable key agreement public key used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The key agreement public key value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string KeyAgreementPublicKey { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable signing private key used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The signing private key value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string SigningPrivateKey { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable signing public key used to identify or correlate this runtime secret file instance with related application state.
        /// </summary>
        /// <value>The signing public key value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string SigningPublicKey { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the MFA seed value that forms part of the runtime secret file state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The MFA seed value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public string MfaSeed { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the trusted peers collection maintained or exposed by this runtime secret file instance for downstream processing.
        /// </summary>
        /// <value>The trusted peers value exposed by <see cref="RuntimeSecretFile"/>.</value>
        public List<OneWireTrustedPeerDescriptor> TrustedPeers { get; set; } = [];
    }
}

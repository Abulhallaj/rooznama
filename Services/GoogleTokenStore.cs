using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rooznama.Services;

// The Google tokens never touch the disk as plain text: the JSON is encrypted before it is written. In the app that is Windows
// DPAPI for the current user, so the file is useless on another account or another machine (a portable copy has to sign in again).

public interface ITokenProtector
{
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
}

[SupportedOSPlatform("windows")]
public sealed class DpapiTokenProtector : ITokenProtector
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Rooznama.GoogleTokens.v1");

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
}

public sealed class GoogleTokenStore
{
    sealed class TokenFile
    {
        [JsonPropertyName("v")] public int Version { get; set; } = 1;
        [JsonPropertyName("tokens")] public GoogleTokens? Tokens { get; set; }
    }

    const int SupportedVersion = 1;

    readonly string _path;
    readonly ITokenProtector _protector;
    readonly Action<string>? _log;

    public GoogleTokenStore(string path, ITokenProtector protector, Action<string>? log = null)
    {
        _path = path;
        _protector = protector;
        _log = log;
    }

    /// <summary>The stored tokens, or null when there are none or they cannot be read (another user or machine, damage). An unreadable file is left alone.</summary>
    public GoogleTokens? Load()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            var file = JsonSerializer.Deserialize<TokenFile>(_protector.Unprotect(File.ReadAllBytes(_path)));
            if (file?.Tokens is null || file.Version > SupportedVersion || string.IsNullOrEmpty(file.Tokens.RefreshToken)) return null;
            return file.Tokens;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            _log?.Invoke($"google tokens: {_path} could not be read ({e.GetType().Name}); sign in again");
            return null;
        }
    }

    /// <summary>Writes the tokens atomically. False when it failed (the old file, if any, is still there).</summary>
    public bool Save(GoogleTokens tokens)
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var bytes = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(new TokenFile { Tokens = tokens }));
            var tmp = _path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, _path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            _log?.Invoke($"google tokens: {_path} could not be written ({e.GetType().Name})");
            return false;
        }
    }

    public void Delete()
    {
        foreach (var path in new[] { _path, _path + ".tmp" })
        {
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log?.Invoke($"google tokens: {path} could not be deleted ({e.GetType().Name})"); }
        }
    }
}

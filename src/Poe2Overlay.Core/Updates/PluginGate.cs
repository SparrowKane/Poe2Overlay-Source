using System.Security.Cryptography;
using System.Text;

namespace Poe2Overlay.Core.Updates;

/// <summary>
/// Keeps plugins unloaded until 'verify' has passed for the current combination of game build and offsets.
/// To remove the feature, set RequireVerifiedBuild to false in the Host's Program.cs.
/// </summary>
public sealed class PluginGate
{
    private readonly bool _enabled;
    private readonly string _path;
    private readonly string _fingerprint;
    private volatile bool _verified;

    public PluginGate(bool enabled, string path, string fingerprint)
    {
        _enabled = enabled;
        _path = path;
        _fingerprint = fingerprint;
        try { _verified = File.Exists(path) && File.ReadAllText(path).Trim() == fingerprint; }
        catch (IOException) { _verified = false; }
    }

    public bool IsOpen => !_enabled || _verified;

    /// <summary>Records a passed verification. The gate opens even if the file cannot be written.</summary>
    public void MarkVerified()
    {
        _verified = true;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, _fingerprint);
    }

    /// <summary>
    /// Describes the game build and what reads it. The stamp values in offsets.json are left out, so running
    /// 'stamp' does not ask for another verification.
    /// </summary>
    public static string Fingerprint(long moduleSize, uint buildTime, string offsetsJson, byte[] gameOffsets)
    {
        var offsets = string.Join('\n', offsetsJson.Split('\n')
            .Where(line => !line.Contains("\"gameVersion\"") && !line.Contains("\"moduleSize\""))
            .Select(line => line.TrimEnd('\r')));
        return $"{moduleSize:X}-{buildTime:X}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(offsets)))}-{Convert.ToHexString(SHA256.HashData(gameOffsets))}";
    }
}

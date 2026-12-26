using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace AreaMap;

// Temporary: where the game keeps quest progress is not known. Each press saves the server data and what it points to,
// so that captures taken before and after a quest step can be compared. Reads only.
public sealed partial class AreaMapPlugin
{
    private const int ServerDataBytes = 0x8000;
    private const int PlayerServerDataBytes = 0x10000;
    private const int MaxListBytes = 0x10000;
    private const int BlockBytes = 0x200;
    private const int MaxDepth = 3;
    private const long MaxCaptureBytes = 64 * 1024 * 1024;
    private Task? _questCapture;
    private volatile bool _recordQuests;
    private long _recordQuestsUntil;
    private string _recordStatus = "";
    private long _recordStatusUntil;

    public override bool Initialise()
    {
        Settings.RecordQuestData.OnPressed += RequestQuestRecord;
        return true;
    }

    private void RequestQuestRecord()
    {
        _recordQuestsUntil = Environment.TickCount64 + 10000;
        _recordQuests = true;
    }

    private void RecordQuests()
    {
        if (!_recordQuests) return;
        var now = Environment.TickCount64;
        // The server data is only read once something has asked for it, so the first ticks may have none.
        if (GameController.ServerData is not { } data)
        {
            if (now > _recordQuestsUntil)
            {
                _recordQuests = false;
                Show("Quest data: no server data to record", 4000);
            }
            return;
        }

        _recordQuests = false;
        if (_questCapture is { IsCompleted: false }) return;
        var folder = Path.Combine(GameController.DataDirectory, "quest-dumps", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var area = GameController.WorldArea?.Id ?? "?";
        var (server, player) = (data.Address, data.PlayerServerDataAddress);
        Show("Recording quest data...", 60000);
        _questCapture = Task.Run(() =>
        {
            try
            {
                Capture(folder, area, server, player);
                Show("Quest data recorded", 4000);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GameController.Log($"[areamap] could not write {folder}: {ex.Message}");
                Show("Quest data: could not write the files", 4000);
            }
        });
    }

    private void Show(string status, int milliseconds)
    {
        _recordStatus = status;
        _recordStatusUntil = Environment.TickCount64 + milliseconds;
    }

    // Follows pointers outwards from the server data, saving each block reached and any name found on the way. Game
    // data rows start with a pointer to their id, so a list of quest flags shows up as a list of names.
    private void Capture(string folder, string area, nint server, nint player)
    {
        Directory.CreateDirectory(folder);
        using var memory = new BinaryWriter(new GZipStream(File.Create(Path.Combine(folder, "memory.bin.gz")), CompressionLevel.Fastest));
        using var names = new StreamWriter(Path.Combine(folder, "names.txt"));
        using var index = new StreamWriter(Path.Combine(folder, "index.txt"));
        names.WriteLine($"area\t{area}");

        var queue = new Queue<(nint Address, int Length, string Path, int Depth)>();
        var seen = new HashSet<nint> { server, player };
        queue.Enqueue((server, ServerDataBytes, "server", 0));
        queue.Enqueue((player, PlayerServerDataBytes, "player", 0));
        var total = 0L;
        while (queue.Count > 0 && total < MaxCaptureBytes)
        {
            var (address, length, path, depth) = queue.Dequeue();
            var block = ReadBlock(address, length);
            if (block.Length == 0) continue;
            total += block.Length;
            memory.Write((long)address);
            memory.Write(block.Length);
            memory.Write(block);
            index.WriteLine($"0x{address:X}\t{path}");

            for (var at = 0; at + 8 <= block.Length; at += 8)
            {
                var value = BinaryPrimitives.ReadInt64LittleEndian(block.AsSpan(at));
                if (!IsPointer(value)) continue;
                var target = (nint)value;
                var child = $"{path}+{at:X}";
                if (NameAt(target) is { } name) names.WriteLine($"{child}\t{name}");
                if (depth >= MaxDepth || !seen.Add(target)) continue;

                // Start, end, end of space: a list, which is read whole.
                var size = BlockBytes;
                if (at + 24 <= block.Length)
                {
                    var last = BinaryPrimitives.ReadInt64LittleEndian(block.AsSpan(at + 8));
                    var end = BinaryPrimitives.ReadInt64LittleEndian(block.AsSpan(at + 16));
                    if (last > value && end >= last && last - value <= MaxListBytes) size = (int)(last - value);
                }
                queue.Enqueue((target, size, child, depth + 1));
            }
        }
    }

    private static bool IsPointer(long value) => value is > 0x10000 and < 0x7FFFFFFFFFFF;

    // As much of a block as can be read: it may run into an unreadable page.
    private byte[] ReadBlock(nint address, int length) =>
        GameController.Memory.ReadBytes(address, length)
        ?? GameController.Memory.ReadBytes(address, Math.Min(length, 0x1000 - (int)(address & 0xFFF)))
        ?? Array.Empty<byte>();

    // The id at this address, or at the address it points to first.
    private string? NameAt(nint address)
    {
        if (Identifier(address) is { } direct) return direct;
        var first = GameController.Memory.ReadPointer(address);
        return IsPointer(first) ? Identifier(first) : null;
    }

    private string? Identifier(nint address)
    {
        var bytes = ReadBlock(address, 128);
        var text = new StringBuilder();
        for (var i = 0; i + 1 < bytes.Length; i += 2)
        {
            var c = (char)(bytes[i] | bytes[i + 1] << 8);
            if (c == 0) return text.Length >= 3 ? text.ToString() : null;
            if (c is < ' ' or > '~') return null;
            text.Append(c);
        }
        return null;
    }
}

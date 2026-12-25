using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Poe2Overlay.Core.Memory;

/// <summary>Read-only search of the game's heap for 8-byte values (for example a type tag).</summary>
public static class HeapScanner
{
    private const int ChunkSize = 4 * 1024 * 1024;

    /// <summary>
    /// Every address holding <paramref name="value"/>, in address order. Several threads search at once, so when there
    /// are more than <paramref name="maxHits"/> matches the ones returned are not necessarily the lowest.
    /// </summary>
    public static List<nint> FindQword(GameProcess game, ulong value, int maxHits = 100_000)
    {
        var chunks = new List<(nint Address, int Length)>();
        foreach (var (regionBase, regionSize) in game.ReadableRegions(privateOnly: true))
            for (long offset = 0; offset < regionSize; offset += ChunkSize)
                chunks.Add((regionBase + (nint)offset, (int)Math.Min(ChunkSize, regionSize - offset)));

        var hits = new ConcurrentBag<nint>();
        var count = 0;
        // Half the cores, at most four, so the game keeps enough to run on.
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };

        Parallel.ForEach(chunks, options, () => new byte[ChunkSize], (chunk, loop, buffer) =>
        {
            // Large reads are slow by nature, so they are left out of the slow-read report.
            if (!game.TryReadUntimed(chunk.Address, buffer.AsSpan(0, chunk.Length))) return buffer;

            ReadOnlySpan<ulong> qwords = MemoryMarshal.Cast<byte, ulong>(buffer.AsSpan(0, chunk.Length & ~7));
            for (var from = 0; from < qwords.Length;)
            {
                var found = qwords[from..].IndexOf(value);
                if (found < 0) break;
                if (Interlocked.Increment(ref count) > maxHits) { loop.Stop(); break; }
                hits.Add(chunk.Address + (nint)((from + found) * 8L));
                from += found + 1;
            }
            return buffer;
        }, _ => { });

        return hits.Order().ToList();
    }
}

using System.Numerics;

namespace Poe2Overlay.Core.Interaction;

/// <summary>
/// The way the pointer travels between two places, shaped like a movement by hand: a slight curve, slow at both ends
/// and fastest in the middle, taking longer for longer distances. Every path differs a little.
/// </summary>
public sealed class MousePath
{
    private readonly Vector2 _from, _first, _second, _to;

    public int DurationMs { get; }

    public MousePath(Vector2 from, Vector2 to, Random random)
    {
        (_from, _to) = (from, to);
        var way = to - from;
        var distance = way.Length();
        var side = distance > 0 ? new Vector2(-way.Y, way.X) / distance : Vector2.Zero;
        // Both control points lie on the same side, so the path is one gentle arc.
        var bend = distance * (random.Next(2) == 0 ? 1f : -1f);
        _first = from + way * Between(random, 0.2f, 0.4f) + side * bend * Between(random, 0.04f, 0.12f);
        _second = from + way * Between(random, 0.6f, 0.8f) + side * bend * Between(random, 0.02f, 0.08f);
        DurationMs = (int)((90f + 110f * MathF.Log2(distance / 30f + 1f)) * Between(random, 0.85f, 1.15f));
    }

    /// <summary>Where the pointer is after a share of <see cref="DurationMs"/>, from 0 to 1.</summary>
    public Vector2 At(float share)
    {
        var s = Math.Clamp(share, 0f, 1f);
        var t = s * s * s * (10f + s * (6f * s - 15f)); // the speed of a hand: rising, then falling
        var u = 1f - t;
        return u * u * u * _from + 3f * u * u * t * _first + 3f * u * t * t * _second + t * t * t * _to;
    }

    private static float Between(Random random, float low, float high) => low + (high - low) * random.NextSingle();
}

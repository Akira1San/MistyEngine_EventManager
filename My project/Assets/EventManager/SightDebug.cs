using System;
using System.Collections.Generic;

/// <summary>
/// The rules behind <c>debug sight &lt;n&gt;</c> / <c>debug sight &lt;n&gt; post &lt;thing&gt; by
/// &lt;n&gt;</c> / <c>debug post &lt;thing&gt; by &lt;n&gt;</c> — one actor's sight overlay, ported
/// from Flax <c>Runtime/SightDebug.cs</c>.
///
/// A per-actor switch, so one enemy can be watched while the rest of the level stays clean. It only
/// remembers what the sheet asked for; the drawing is <c>EventRuntime.Sight.cs</c>. Keeping the
/// state here means the words can be checked without the engine, the same split
/// <c>Wanderer</c> uses.
///
/// <b>Units:</b> metres, so Flax's 260 cm sight ring is <b>2.6 m</b>. Flax's 50 cm ray height is
/// <b>0.5 m</b> and its 2 cm ring lift is <b>0.02 m</b>.
///
/// Nothing in the game reads it: an overlay is invisible to gameplay and costs one dictionary entry
/// per debugged actor.
/// </summary>
public class SightDebug
{
    /// <summary>How high above an actor's pivot the sight ray runs, in metres (Flax
    /// <c>SightRayEyeHeight</c>, 50 cm).</summary>
    public const double RayEyeHeight = 0.5;

    /// <summary>How far above the floor a ground ring sits, in metres (Flax
    /// <c>SightRingLift</c>, 2 cm), so it is not lost inside the floor slab.</summary>
    public const double RingLift = 0.02;

    /// <summary>Line segments in one ring (Flax <c>SightRingSegments</c>), so a ring is as round as
    /// Flax drew it.</summary>
    public const int RingSegments = 48;

    /// <summary>What one actor's overlay shows. A zero radius switches that part off.</summary>
    public class Overlay
    {
        /// <summary>The sight ring radius in metres; 0 = no ring and no sight ray.</summary>
        public double SightRadius;

        /// <summary>The guard post the leash ring is centred on, or null for none.</summary>
        public object Post;

        /// <summary>The leash radius in metres; 0 = no post ring.</summary>
        public double PostRadius;

        public bool ShowsSight => SightRadius > 0;

        public bool ShowsPost => Post != null && PostRadius > 0;

        /// <summary>
        /// Whether the sight ray is drawn to something <paramref name="distance"/> away: only while
        /// it is inside the ring. A hero across the level would otherwise get a line running over
        /// the whole map, which reads as noise rather than as "this enemy can see you". The edge
        /// counts, matching the <c>distance &lt;= range</c> the sight trigger itself uses.
        /// </summary>
        public bool ShowsRayTo(double distance)
        {
            return ShowsSight && distance <= SightRadius;
        }
    }

    private readonly Dictionary<object, Overlay> actors = new Dictionary<object, Overlay>();

    /// <summary>
    /// Writes one actor's overlay. Both parts zero (or a null post) means "nothing to draw", which
    /// clears the entry instead of leaving an invisible one behind. Every call replaces the whole
    /// overlay, because the words name what to draw rather than adding to it.
    /// </summary>
    public void Set(object actor, double sightRadius, object post, double postRadius)
    {
        if (actor == null)
            return;
        if (sightRadius <= 0 && (post == null || postRadius <= 0))
        {
            actors.Remove(actor);
            return;
        }
        actors[actor] = new Overlay
        {
            SightRadius = sightRadius > 0 ? sightRadius : 0,
            Post = post,
            PostRadius = postRadius > 0 ? postRadius : 0,
        };
    }

    public bool TryGet(object actor, out Overlay overlay)
    {
        overlay = null;
        return actor != null && actors.TryGetValue(actor, out overlay);
    }

    public bool IsShowing(object actor)
    {
        return TryGet(actor, out _);
    }

    /// <summary><c>debug off</c>: drops this actor's overlay.</summary>
    public void Clear(object actor)
    {
        if (actor != null)
            actors.Remove(actor);
    }

    /// <summary>Every actor with an overlay (the drawing half draws them each tick). It makes a new
    /// list, so a per-tick caller uses <see cref="Fill"/> and <see cref="Count"/> instead.</summary>
    public List<object> ActiveActors()
    {
        return new List<object>(actors.Keys);
    }

    /// <summary>How many actors have an overlay. The idle path reads this and stops, so a tick with
    /// nothing to draw allocates nothing.</summary>
    public int Count => actors.Count;

    /// <summary>
    /// Writes every actor with an overlay into <paramref name="into"/> and gives the number. The list
    /// is the caller's own and is cleared first, so a per-tick caller reuses one list and allocates
    /// nothing after the first frame it draws.
    /// </summary>
    public int Fill(List<object> into)
    {
        if (into == null)
            return actors.Count;
        into.Clear();
        foreach (object actor in actors.Keys)
            into.Add(actor);
        return into.Count;
    }

    /// <summary>A scene restart, or a test's clean slate.</summary>
    public void ClearAll()
    {
        actors.Clear();
    }

    /// <summary>
    /// One point of a ground ring, in metres, relative to its centre: angle
    /// <paramref name="index"/> / <paramref name="segments"/> of a full turn. Index
    /// <paramref name="segments"/> lands back on index 0, so a ring closes on itself. A ring with no
    /// segments is a point at the radius on +X.
    /// </summary>
    public static void RingPoint(int index, int segments, double radius, out double x, out double z)
    {
        if (segments <= 0)
        {
            x = radius;
            z = 0.0;
            return;
        }
        double angle = index / (double)segments * Math.PI * 2.0;
        x = Math.Cos(angle) * radius;
        z = Math.Sin(angle) * radius;
    }

    /// <summary>How many bars one ground ring costs: one per segment.</summary>
    public static int RingBars(double radius)
    {
        return radius > 0 ? RingSegments : 0;
    }
}

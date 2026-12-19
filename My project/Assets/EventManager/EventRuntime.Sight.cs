using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of the editor-play sight overlay (Flax <c>Bridge/FlaxActions/FlaxActions.Navigation.cs</c>,
/// <c>DrawSightDebug</c>, and <c>Runtime/SightDebug.cs</c>). The decisions stay in
/// <see cref="SightDebug"/>; this partial only records what a sheet asked for and puts shapes on the
/// screen.
///
/// <b>What is drawn:</b> a cyan ground ring at the actor's sight radius, a flat ribbon to the
/// nearest player while that player is inside the ring (green while the line of sight is clear, red
/// while something blocks it, the same answer <c>me sees player</c> reads), and an amber ring round
/// the guard post at its leash radius.
///
/// <b>Why bars:</b> the engine has no debug-draw line and no canvas. It does have flat meshes, so
/// every shape is one thin quad cloned from an authored 1 m plate named <c>SightDebugBar</c>, the
/// same stamp the selection boxes use. Put one in the scene; without it the words still record and
/// nothing is drawn, with one warning that says what to add.
///
/// <b>Deviation, the ray:</b> Flax drew the sight ray with <c>DebugDraw.DrawLine</c>, which this
/// engine does not have. The ray is a flat ribbon at Flax's 0.5 m eye height, so it reads from a
/// raised or top-down view and is nearly invisible edge-on.
///
/// <b>Cost:</b> the tick is free when no actor asked for an overlay — one count of the table, no
/// list, no scan, no camera read. A drawn frame allocates nothing after the first: the bar list is
/// reused and the bars, their renderers and one material wrapper each are pooled.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// True when <paramref name="target"/> lies inside <paramref name="subject"/>'s authored
    /// <c>my SightFOV</c> cone (degrees, default 360 = full circle). The runtime-level half of
    /// <see cref="SightCone"/>: it reads the subject's forward vector and its own variable, and it
    /// answers true for any subject that is not an engine actor (plain objects in a test world)
    /// or that writes no width, so the raycast remains the only test such sheets ever see.
    /// </summary>
    internal static bool WithinSightFieldOfView(EventVariables variables, object subject, object target)
    {
        var from = subject as GameObject;
        var to = target as GameObject;
        if (from == null || to == null)
            return true;
        double width = LocalNumber(variables, from, SightCone.Variable, SightCone.DefaultFieldOfView);
        if (width >= 360.0)
            return true;
        Vector3 a = from.transform.position;
        Vector3 b = to.transform.position;
        Vector3 forward = from.transform.forward;
        return SightCone.InFieldOfView(b.x - a.x, b.z - a.z, forward.x, forward.z, width);
    }

    /// <summary>The authored plate every overlay bar is cloned from.</summary>
    public const string SightBarName = "SightDebugBar";

    /// <summary>How wide one bar is, in metres — a ribbon, not a road.</summary>
    private const double SightBarWidth = 0.04;

    private static readonly Color SightRingColor = new Color(0.25f, 0.85f, 1f, 1f);
    private static readonly Color SightPostColor = new Color(1f, 0.8f, 0.2f, 1f);
    private static readonly Color SightClearColor = new Color(0.2f, 1f, 0.3f, 1f);
    private static readonly Color SightBlockedColor = new Color(1f, 0.25f, 0.2f, 1f);

    /// <summary>Every actor's current overlay (Flax <c>EventRuntime.Sight</c>).</summary>
    public readonly SightDebug Sight = new SightDebug();

    private sealed class SightBarPool
    {
        public GameObject Template;
        public bool TemplateMissing;
        public readonly List<GameObject> Bars = new List<GameObject>();
        public readonly List<Renderer> Renderers = new List<Renderer>();
        public readonly List<Material> Materials = new List<Material>();
        public int Used;
    }

    private SightBarPool sightBars;

    /// <summary>The actors with an overlay, refilled each tick. The table writes into this list, so a
    /// drawn frame allocates no list either.</summary>
    private readonly List<object> sightActors = new List<object>();

    /// <summary>How many bars were drawn last frame — what a test or a HUD asks.</summary>
    public int SightOverlayBars => sightBars != null ? sightBars.Used : 0;

    /// <summary>
    /// Writes one sheet's overlay from the <c>debug</c> words. A post name that is not in the scene
    /// is dropped with one warning: the sight ring is still worth drawing without its leash ring.
    /// </summary>
    private void SetSightDebug(EventContext context, ActionSpec spec)
    {
        GameObject actor = context.Me;
        if (actor == null)
            return;
        object post = null;
        if (spec.HasPostRadius && spec.PostRadius > 0)
        {
            post = ResolveActor(context, spec.Thing);
            if (post == null && warnedActions.Add("sight-post:" + actor.name + ":" + spec.Thing))
                Debug.Log("Event sheet: \u201C" + actor.name + "\u201D asked for a ring round \u201C" +
                          spec.Thing + "\u201D, which is not in the scene.");
        }
        Sight.Set(actor, spec.HasSightRadius ? spec.SightRadius : 0.0, post,
            spec.HasPostRadius ? spec.PostRadius : 0.0);
    }

    /// <summary>
    /// One frame of the overlay, drawn after the camera has settled. Flax gated this on the editor
    /// (<c>#if FLAX_EDITOR</c>) because only the editor renders <c>DebugDraw</c>; this engine has no
    /// such gate, so the words are the only switch — a sheet that never writes one pays nothing.
    /// </summary>
    private void TickSightDebug()
    {
        // The idle path is free: one count, no list, no scan.
        if (Sight.Count == 0)
        {
            HideSightBars();
            return;
        }

        EnsureSightBarTemplate();
        if (sightBars.Template == null)
        {
            WarnSightBarMissing();
            HideSightBars();
            return;
        }
        if (sightBars.Used > 0)
        {
            sightBars.Used = 0;
            HideUnusedSightBars();
        }

        int count = Sight.Fill(sightActors);
        for (int i = 0; i < count; i++)
        {
            object key = sightActors[i];
            var actor = key as GameObject;
            if (actor == null)
            {
                Sight.Clear(key);
                continue;
            }
            if (!Sight.TryGet(actor, out SightDebug.Overlay overlay))
                continue;
            if (overlay.ShowsSight)
            {
                DrawSightRing(actor.transform.position, (float)overlay.SightRadius, SightRingColor);
                GameObject player = NearestPlayer(actor);
                if (player != null && World != null)
                {
                    double distance = World.Distance(actor, player);
                    // The ray only exists while the player is inside the ring: a hero across the
                    // level would draw a line over the whole map, which is noise rather than a
                    // sighting. The ring still shows where the range ends.
                    if (overlay.ShowsRayTo(distance))
                    {
                        bool clear = World.CanSee(actor, player) &&
                                     WithinSightFieldOfView(Variables, actor, player);
                        Vector3 eye = actor.transform.position + new Vector3(0f, (float)SightDebug.RayEyeHeight, 0f);
                        Vector3 target = player.transform.position + new Vector3(0f, (float)SightDebug.RayEyeHeight, 0f);
                        DrawSightBar(eye, target, SightBarWidth,
                            clear ? SightClearColor : SightBlockedColor);
                    }
                }
            }
            if (overlay.ShowsPost && overlay.Post is GameObject post && post != null)
                DrawSightRing(post.transform.position, (float)overlay.PostRadius, SightPostColor);
        }

        HideUnusedSightBars();
    }

    /// <summary>A ring on the ground plane, so a sight or leash radius reads as a circle in a
    /// top-down view instead of a sphere hanging in the air.</summary>
    private void DrawSightRing(Vector3 centre, float radius, Color color)
    {
        if (radius <= 0f)
            return;
        centre += new Vector3(0f, (float)SightDebug.RingLift, 0f);
        for (int i = 0; i < SightDebug.RingSegments; i++)
        {
            SightDebug.RingPoint(i, SightDebug.RingSegments, radius, out double x1, out double z1);
            SightDebug.RingPoint(i + 1, SightDebug.RingSegments, radius, out double x2, out double z2);
            DrawSightBar(centre + new Vector3((float)x1, 0f, (float)z1),
                centre + new Vector3((float)x2, 0f, (float)z2), SightBarWidth, color);
        }
    }

    /// <summary>
    /// One bar from <paramref name="a"/> to <paramref name="b"/>, lying flat: the plate's normal
    /// points up and its length runs along the segment. The plate is the scene's own 1 m stamp, so
    /// the scale is the shape's size in metres.
    /// </summary>
    private void DrawSightBar(Vector3 a, Vector3 b, double width, Color color)
    {
        Vector3 delta = b - a;
        float length = delta.magnitude;
        if (length <= 1e-4f)
            return;
        GameObject bar = TakeSightBar();
        if (bar == null)
            return;
        Vector3 direction = delta / length;
        bar.transform.position = a + delta * 0.5f;
        bar.transform.rotation = Quaternion.LookRotation(Vector3.up, direction);
        bar.transform.localScale = new Vector3((float)width, length, 1f);

        Renderer renderer = sightBars.Renderers[sightBars.Used];
        if (renderer != null)
            renderer.enabled = true;
        // The wrapper is pooled, so a drawn frame makes no Material object. A template still on the
        // engine's Default-Material cannot take a colour, and the engine throws for it; the bar is
        // then drawn in the template's own colour.
        Material material = sightBars.Materials[sightBars.Used];
        if (material != null)
        {
            try
            {
                material.color = color;
            }
            catch (InvalidOperationException)
            {
                if (warnedActions.Add("sight-debug-material"))
                    Debug.Log("EventRuntime: assign a material to \"" + SightBarName +
                              "\" to colour the sight overlay; it keeps its own colour for now.");
            }
        }
        if (!bar.activeSelf)
            bar.SetActive(true);
        sightBars.Used++;
    }

    /// <summary>Finds the template once. A scene without one still records the words; it shows
    /// nothing.</summary>
    private void EnsureSightBarTemplate()
    {
        if (sightBars == null)
            sightBars = new SightBarPool();
        if (sightBars.Template != null || sightBars.TemplateMissing)
            return;
        sightBars.Template = GameObject.Find(SightBarName);
        if (sightBars.Template == null)
            sightBars.TemplateMissing = true;
    }

    /// <summary>Hands out one bar: a pooled clone when there is one, else a new clone of the
    /// template. The template is hidden while it stamps, so only bars show.</summary>
    private GameObject TakeSightBar()
    {
        if (sightBars.Used < sightBars.Bars.Count)
            return sightBars.Bars[sightBars.Used];

        GameObject template = sightBars.Template;
        if (template == null)
            return null;
        bool wasActive = template.activeSelf;
        if (!wasActive)
            template.SetActive(true);
        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        clone.name = SightBarName + " " + sightBars.Bars.Count;
        Renderer renderer = clone.GetComponent<Renderer>();
        if (renderer != null)
            renderer.enabled = true;
        if (!wasActive)
            template.SetActive(false);

        sightBars.Bars.Add(clone);
        sightBars.Renderers.Add(renderer);
        sightBars.Materials.Add(renderer != null ? renderer.material : null);
        return clone;
    }

    /// <summary>Hides every bar the frame did not use.</summary>
    private void HideUnusedSightBars()
    {
        if (sightBars == null)
            return;
        for (int i = sightBars.Used; i < sightBars.Bars.Count; i++)
        {
            GameObject bar = sightBars.Bars[i];
            if (bar != null && bar.activeSelf)
                bar.SetActive(false);
        }
    }

    /// <summary>Puts every bar away — no overlay, or no template to clone.</summary>
    private void HideSightBars()
    {
        if (sightBars == null)
            return;
        sightBars.Used = 0;
        HideUnusedSightBars();
    }

    /// <summary>Says once what the scene is missing, in the same treatment the selection boxes get.</summary>
    private void WarnSightBarMissing()
    {
        if (sightBars != null && sightBars.TemplateMissing && warnedActions.Add("sight-debug-bar"))
            Debug.Log("EventRuntime: the sight overlay needs a flat quad actor called \"" + SightBarName +
                      "\" to draw its rings and ray. Put one in the scene; the words still work without it.");
    }
}

using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The running half of the camera peek (62f port of Flax <c>Bridge/CoverCamera.cs</c>,
/// Task_FPS Phase 3 Part D). The rules are engine-free in <see cref="CoverPeek"/>; this part finds
/// the player's camera child and slides it.
///
/// <b>Why not a component:</b> Flax put this on the player as a <c>Script</c>. Misty has no
/// components beyond the engine's own, so the tick does the same work for every sheet that writes
/// <c>my Peek</c> or <c>my InCover</c>. A sheet that writes neither pays two dictionary reads.
///
/// <b>The slide is added, never written whole.</b> Each tick adds only this tick's own travel to
/// wherever the eye is now, so another rule that moves the same eye keeps its change: the crouch
/// stance lowers the camera child, and a peek that put back a remembered centre would lift the
/// crouched eye up again. A camera that is destroyed or re-found restarts its slide at zero.
///
/// <b>The stance saves the eye without this slide.</b> `crouch` remembers the eye's position so
/// `stand` can put it back, and that memory must not hold a slide the peek owns: the stance asks
/// <see cref="PeekSlide"/> for the slide applied right now, saves the eye minus it, and adds the
/// slide of the moment back when it stands. So a peek that was active at the crouch leaves no
/// side offset behind, and a peek made while crouched survives the stand.
///
/// <b>A sheet that stops peeking gets its eye back.</b> When the runtime drops a peek state (the
/// sheet no longer writes `my Peek` / `my InCover`, or it left the scene) it first takes the slide
/// out of the eye with <see cref="TakeBackSlide"/>, so the camera is not left off centre. The
/// stance then saves and restores an eye with no peek slide in it.
///
/// <b>What a sheet writes:</b> <c>my Peek</c> (-1 left, 0 centre, 1 right), <c>my InCover</c>
/// (1 while in cover; 0 returns the camera to centre), and optionally <c>my PeekDistance</c>
/// (metres, 0.4 by default — Flax's 40 cm) and <c>my PeekSpeed</c> (metres a second, 1.2 by
/// default — Flax's 120 cm). Nothing is written back: the sheet owns the numbers.
/// </summary>
public partial class EventRuntime
{
    private const string PeekDistanceVariable = "PeekDistance";
    private const string PeekSpeedVariable = "PeekSpeed";

    /// <summary>Flax slid 40 cm at full peek; this port counts metres.</summary>
    private const double DefaultPeekDistance = 0.4;

    /// <summary>Flax eased at 120 cm/s; this port counts metres.</summary>
    private const double DefaultPeekSpeed = 1.2;

    /// <summary>One camera and how far it is slid from where it was found.</summary>
    private sealed class CoverState
    {
        public Camera Eye;
        public double Offset;
    }

    private readonly Dictionary<SheetInstance, CoverState> coverCameras =
        new Dictionary<SheetInstance, CoverState>();

    /// <summary>
    /// One tick of every peek camera. Run with the other per-actor managers, before the camera rig
    /// settles, so the view this frame uses this frame's slide.
    /// </summary>
    private void TickCoverCameras()
    {
        if (coverCameras.Count > 0)
        {
            var stale = new List<SheetInstance>();
            foreach (KeyValuePair<SheetInstance, CoverState> pair in coverCameras)
                if (!Alive(pair.Key))
                    stale.Add(pair.Key);
            for (int i = 0; i < stale.Count; i++)
            {
                if (coverCameras.TryGetValue(stale[i], out CoverState gone))
                    TakeBackSlide(gone);
                coverCameras.Remove(stale[i]);
            }
        }

        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !Alive(sheet) || sheet.Actor == null || sheet.Variables == null)
                continue;
            object actor = sheet.Actor;
            EventVariables variables = sheet.Variables;
            // One dictionary read each: a sheet that never peeks is not touched again.
            if (!variables.HasLocal(actor, CoverPeek.PeekVariable) &&
                !variables.HasLocal(actor, CoverPeek.CoverVariable))
            {
                // The sheet dropped its peek words while the camera was slid: put the eye back where
                // it sat before the peek instead of forgetting it off centre.
                if (coverCameras.TryGetValue(sheet, out CoverState leaving))
                    TakeBackSlide(leaving);
                coverCameras.Remove(sheet);
                continue;
            }

            if (!coverCameras.TryGetValue(sheet, out CoverState state))
            {
                state = new CoverState();
                coverCameras[sheet] = state;
            }
            if (state.Eye == null)
            {
                state.Eye = sheet.Actor.GetComponentInChildren<Camera>();
                // A fresh eye carries none of the old slide, so the slide starts again from zero
                // instead of jumping by what the last eye held.
                state.Offset = 0.0;
                if (state.Eye == null)
                {
                    if (warnedActions.Add("peek-camera:" + sheet.ActorName))
                        Debug.Log("EventRuntime: \"" + sheet.ActorName + "\" writes `my Peek` but has no Camera " +
                                  "child to slide — add a camera under the player for the peek to move.");
                    coverCameras.Remove(sheet);
                    continue;
                }
            }
            double peek = NumberOf(variables, actor, CoverPeek.PeekVariable);
            double cover = NumberOf(variables, actor, CoverPeek.CoverVariable);
            double distance = Has(variables, actor, PeekDistanceVariable)
                ? NumberOf(variables, actor, PeekDistanceVariable)
                : DefaultPeekDistance;
            double speed = Has(variables, actor, PeekSpeedVariable)
                ? NumberOf(variables, actor, PeekSpeedVariable)
                : DefaultPeekSpeed;

            double previous = state.Offset;
            double target = CoverPeek.Target(peek, cover, distance);
            state.Offset = CoverPeek.Step(state.Offset, target, speed, Misty.Time.deltaTime);

            // Only this tick's own travel is added, on top of where the eye is now, so a rule that
            // moved the eye first (the crouch stance lowers it) keeps its change. The slide is
            // lateral in the eye's own space, so a rotated pivot still peeks sideways.
            float slide = (float)(state.Offset - previous);
            if (slide == 0f)
                continue;
            Transform eye = state.Eye.transform;
            Transform parent = eye.parent;
            Vector3 moved = eye.position + eye.right.normalized * slide;
            eye.localPosition = parent != null ? parent.InverseTransformPoint(moved) : moved;
        }
    }

    /// <summary>
    /// Takes the peek's slide back out of its eye, so the camera returns to the spot it sat on
    /// before the peek. A sheet that stops writing `my Peek` / `my InCover` while slid is therefore
    /// not left off centre, and the stance's saved rest then holds no peek slide either. Nothing is
    /// moved when nothing was slid, and a camera that was destroyed is skipped.
    /// </summary>
    private static void TakeBackSlide(CoverState state)
    {
        if (state == null || state.Eye == null || state.Offset == 0.0)
            return;
        Transform eye = state.Eye.transform;
        if (eye == null)
            return;
        // The same measurement the tick adds with, in reverse, so the eye lands on its rest spot.
        Transform parent = eye.parent;
        Vector3 moved = eye.position - eye.right.normalized * (float)state.Offset;
        eye.localPosition = parent != null ? parent.InverseTransformPoint(moved) : moved;
        state.Offset = 0.0;
    }

    /// <summary>
    /// How far the peek has slid that eye right now, as a local offset on the eye (in its parent's
    /// space). The stance saves the eye's rest position as its position minus this slide, and adds
    /// the current slide back when it stands, so the peek's own side slide is never baked into the
    /// remembered height. Zero when the peek does not move this eye.
    /// </summary>
    internal Vector3 PeekSlide(Transform eye)
    {
        if (eye == null)
            return Vector3.zero;
        foreach (KeyValuePair<SheetInstance, CoverState> pair in coverCameras)
        {
            CoverState state = pair.Value;
            if (state == null || state.Eye == null || state.Eye.transform != eye || state.Offset == 0.0)
                continue;
            // Measured, not assumed: the slide is the eye's current position minus the spot its own
            // offset says it came from, both in the parent's space, so a parent's rotation and
            // scale are already in the answer.
            Transform parent = eye.parent;
            Vector3 moved = eye.position - eye.right.normalized * (float)state.Offset;
            Vector3 rest = parent != null ? parent.InverseTransformPoint(moved) : moved;
            return eye.localPosition - rest;
        }
        return Vector3.zero;
    }

    private static bool Has(EventVariables variables, object actor, string name)
    {
        return variables != null && actor != null && variables.HasLocal(actor, name);
    }

    private static double NumberOf(EventVariables variables, object actor, string name)
    {
        if (!Has(variables, actor, name))
            return 0.0;
        return variables.GetLocal(actor, name).AsNumber();
    }
}

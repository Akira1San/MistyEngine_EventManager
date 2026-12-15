using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The body half of the stance (Flax <c>Runtime/Stance.cs</c> over the bridge's capsule work): a
/// crouch shortens the actor's own <c>CharacterController</c>, sinks it so the feet stay on the
/// floor, and lowers the first-person camera child with the head. <c>stand</c> puts the authored
/// numbers back.
///
/// The sheet only flips <see cref="SheetInstance.Crouched"/> — the words <c>crouch</c>,
/// <c>stand</c> and <c>toggle crouch</c>, or a duct that holds the crawl posture. This tick reads
/// that flag every frame, so a sheet, a duct or a saved state all get the same body without a
/// second code path, and a posture the runtime never applied is never restored.
///
/// <b>What it can resize:</b> Misty's <c>CapsuleCollider</c> carries no size, so the shorter body
/// is the <c>CharacterController</c> the actor has; an actor with only a capsule keeps its shape
/// and still gets the lower eye, exactly as Flax treats a body without a controller. The authored
/// height, centre and eye offset are remembered once, so <c>stand</c> restores the scene's own
/// numbers rather than a guess. The eye's memory leaves the camera peek's own slide out of it (the
/// peek slides that same camera child), so a peek that was active at the crouch is not baked into
/// the height `stand` puts back.
/// </summary>
public partial class EventRuntime
{
    /// <summary>What the runtime changed on one crouched actor, so `stand` can undo it.</summary>
    private sealed class StanceShape
    {
        public CharacterController Controller;
        public float StandHeight;
        public float StandCentre;
        public Transform Eye;
        public Vector3 StandEyePosition;
    }

    private readonly Dictionary<GameObject, StanceShape> stanceShapes =
        new Dictionary<GameObject, StanceShape>();

    /// <summary>
    /// One tick of every sheet's posture: crouch a body that was not crouched yet, stand one that
    /// left the posture, and forget actors that left the scene.
    /// </summary>
    private void TickStances()
    {
        if (stanceShapes.Count > 0)
            PruneStances();

        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor == null)
                continue;
            GameObject actor = sheet.Actor;
            bool applied = stanceShapes.TryGetValue(actor, out StanceShape shape);
            if (sheet.Crouched && !applied)
                ApplyCrouch(actor);
            else if (!sheet.Crouched && applied)
                RestoreStance(actor, shape);
        }
    }

    /// <summary>Drop the records of actors that were destroyed or left the scene.</summary>
    private void PruneStances()
    {
        List<GameObject> gone = null;
        foreach (KeyValuePair<GameObject, StanceShape> pair in stanceShapes)
        {
            if (pair.Key != null)
                continue;
            (gone ??= new List<GameObject>()).Add(pair.Key);
        }
        if (gone == null)
            return;
        foreach (GameObject actor in gone)
            stanceShapes.Remove(actor);
    }

    /// <summary>
    /// Shorten the body and lower the eye, remembering the authored numbers first. An actor with
    /// neither a controller nor a camera child is left alone and gets no record, so the tick does
    /// not keep asking.
    /// </summary>
    private void ApplyCrouch(GameObject actor)
    {
        StanceShape shape = new StanceShape();
        bool changed = false;

        CharacterController controller = actor.GetComponent<CharacterController>();
        if (controller != null)
        {
            shape.Controller = controller;
            shape.StandHeight = controller.height;
            shape.StandCentre = controller.center.y;
        }

        double standHeight = shape.Controller != null && shape.StandHeight > 0f
            ? shape.StandHeight
            : CrouchStance.DefaultBodyHeight;
        double crouchHeight = CrouchStance.Height(standHeight);

        if (shape.Controller != null && shape.StandHeight > 0f)
        {
            controller.height = (float)crouchHeight;
            Vector3 centre = controller.center;
            centre.y = (float)CrouchStance.Centre(shape.StandHeight, shape.StandCentre, crouchHeight);
            controller.center = centre;
            changed = true;
        }

        Camera eye = actor.GetComponentInChildren<Camera>();
        if (eye != null)
        {
            shape.Eye = eye.transform;
            // The peek slides this same eye every tick with its own amounts, so the remembered rest
            // leaves the peek's slide out of it: a peek active now must not be baked into the height
            // `stand` puts back.
            shape.StandEyePosition = shape.Eye.localPosition - PeekSlide(shape.Eye);
            // Lower only the height: the side the peek put the eye on stays where the peek has it.
            Vector3 lowered = shape.Eye.localPosition;
            lowered.y = (float)CrouchStance.Eye(shape.StandEyePosition.y, standHeight, crouchHeight);
            if (lowered.y != shape.Eye.localPosition.y)
            {
                shape.Eye.localPosition = lowered;
                changed = true;
            }
        }

        if (changed)
            stanceShapes[actor] = shape;
    }

    /// <summary>How far inside the crouched body the headroom ray starts (m), so the ray does not
    /// begin on the body's own top face.</summary>
    private const float HeadroomSkin = 0.02f;

    /// <summary>
    /// `stand`'s headroom check: true when the space a standing body would need above the crouched
    /// head is free of anything solid. The ray starts just inside the body's own top and runs the
    /// height the crouch took away plus a small margin, so a lid that only just clears the head
    /// still holds the crouch. The actor's own colliders and its children's are skipped.
    ///
    /// True when the runtime is not crouching this actor: there is nothing to stand up from.
    /// </summary>
    internal bool HasHeadroom(GameObject actor)
    {
        if (actor == null || !stanceShapes.TryGetValue(actor, out StanceShape shape))
            return true;
        double standHeight = shape.StandHeight > 0f ? shape.StandHeight : CrouchStance.DefaultBodyHeight;
        double crouchHeight = shape.Controller != null
            ? shape.Controller.height
            : CrouchStance.Height(standHeight);
        double needed = CrouchStance.Headroom(standHeight, crouchHeight, CrouchStance.HeadroomMargin);
        if (needed <= 0.0)
            return true;
        Transform body = actor.transform;
        Vector3 top = shape.Controller != null
            ? body.position + body.up * (shape.Controller.center.y + shape.Controller.height * 0.5f)
            : body.position + body.up * (float)crouchHeight;
        Vector3 from = top - body.up * HeadroomSkin;
        RaycastHit[] hits = Physics.RaycastAll(from, body.up, (float)needed + HeadroomSkin);
        foreach (RaycastHit hit in hits)
        {
            if (hit.distance < HeadroomSkin)
                continue;
            bool self = false;
            for (Transform t = hit.transform; t != null; t = t.parent)
            {
                if (t.gameObject == actor)
                {
                    self = true;
                    break;
                }
            }
            if (!self)
                return false;
        }
        return true;
    }

    /// <summary>Says once why `stand` did nothing, so a sheet that writes it every tick says it once.</summary>
    internal void WarnNoHeadroom(GameObject actor)
    {
        if (actor == null || !warnedActions.Add("headroom:" + actor.name))
            return;
        Debug.Log("Event sheet: \u201C" + actor.name + "\u201D has no room to stand \u2014 something solid is " +
            "just above it. It stays crouched until it moves clear.");
    }

    /// <summary>Put the authored height, centre and eye offset back.</summary>
    private void RestoreStance(GameObject actor, StanceShape shape)
    {
        stanceShapes.Remove(actor);
        if (shape == null)
            return;
        if (shape.Controller != null)
        {
            shape.Controller.height = shape.StandHeight;
            Vector3 centre = shape.Controller.center;
            centre.y = shape.StandCentre;
            shape.Controller.center = centre;
        }
        // The remembered rest has no peek slide in it, so the slide the peek holds now is added
        // back: a peek active at the crouch is not restored, and one made while crouched stays.
        if (shape.Eye != null)
            shape.Eye.localPosition = shape.StandEyePosition + PeekSlide(shape.Eye);
    }
}

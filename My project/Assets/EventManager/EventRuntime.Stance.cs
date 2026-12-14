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
/// numbers rather than a guess.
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
            shape.StandEyePosition = shape.Eye.localPosition;
            Vector3 lowered = shape.StandEyePosition;
            lowered.y = (float)CrouchStance.Eye(shape.StandEyePosition.y, standHeight, crouchHeight);
            if (lowered.y != shape.StandEyePosition.y)
            {
                shape.Eye.localPosition = lowered;
                changed = true;
            }
        }

        if (changed)
            stanceShapes[actor] = shape;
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
        if (shape.Eye != null)
            shape.Eye.localPosition = shape.StandEyePosition;
    }
}

using Misty;

/// <summary>
/// The action dispatcher (section 63 follow-up): `Execute` sends one action to the helper
/// for its verb family. The families live in EventRuntime.Execute.*.cs; every verb is in
/// exactly one.
/// </summary>
public partial class EventRuntime
{
    private void Execute(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            // ---- movement ----
            case ActionVerb.Move:
            case ActionVerb.StopMoving:
            case ActionVerb.Turn:
            case ActionVerb.LookAt:
            case ActionVerb.Face:
            case ActionVerb.Goto:
            case ActionVerb.Teleport:
            case ActionVerb.Respawn:
            case ActionVerb.Scale:
            case ActionVerb.Jump:
            case ActionVerb.WallJump:
            case ActionVerb.Bounce:
            case ActionVerb.Crouch:
            case ActionVerb.Stand:
            case ActionVerb.ToggleCrouch:
            case ActionVerb.Sprint:
            case ActionVerb.Walk:
            case ActionVerb.ToggleSprint:
            case ActionVerb.Push:
            case ActionVerb.Climb:
            case ActionVerb.StopClimbing:
            case ActionVerb.Grab:
            case ActionVerb.StopGrab:
            case ActionVerb.Wander:
            case ActionVerb.Still:
            case ActionVerb.MovePlatform:
            ExecuteMovement(context, spec);
            break;
            // ---- orders ----
            case ActionVerb.Select:
            case ActionVerb.Deselect:
            case ActionVerb.Selected:
            case ActionVerb.AttackMove:
            case ActionVerb.Attack:
            case ActionVerb.Gather:
            case ActionVerb.Repair:
            case ActionVerb.StopOrder:
            case ActionVerb.HoldPosition:
            case ActionVerb.AddOrderToQueue:
            case ActionVerb.ClearOrders:
            case ActionVerb.SetRallyPoint:
            case ActionVerb.Place:
            case ActionVerb.Train:
            case ActionVerb.CancelBuild:
            case ActionVerb.CancelTraining:
            case ActionVerb.Research:
            case ActionVerb.CancelResearch:
            case ActionVerb.LiftOff:
            case ActionVerb.Land:
            case ActionVerb.Fly:
            ExecuteOrders(context, spec);
            break;
            // ---- items ----
            case ActionVerb.Spawn:
            case ActionVerb.Destroy:
            case ActionVerb.Use:
            case ActionVerb.SpawnLoot:
            case ActionVerb.RollLoot:
            case ActionVerb.Cast:
            case ActionVerb.SpendSkillPoint:
            case ActionVerb.ResetSkills:
            case ActionVerb.PutOnCooldown:
            ExecuteItems(context, spec);
            break;
            // ---- dialogue ----
            case ActionVerb.Hide:
            case ActionVerb.Show:
            case ActionVerb.ShowGroup:
            case ActionVerb.HideGroup:
            case ActionVerb.Toggle:
            case ActionVerb.ShowText:
            case ActionVerb.HideText:
            case ActionVerb.Print:
            ExecuteDialogue(context, spec);
            break;
            // ---- camera ----
            case ActionVerb.CameraFollow:
            case ActionVerb.CameraLooksAt:
            case ActionVerb.CameraAt:
            case ActionVerb.CameraSwitch:
            case ActionVerb.CameraFree:
            case ActionVerb.ZoomCamera:
            case ActionVerb.PanCamera:
            case ActionVerb.ShakeCamera:
            ExecuteCamera(context, spec);
            break;
            // ---- stats ----
            case ActionVerb.SetTimeScale:
            case ActionVerb.EnemyType:
            case ActionVerb.PlayerJoins:
            case ActionVerb.PlayerDies:
            case ActionVerb.PlayerKills:
            case ActionVerb.Set:
            case ActionVerb.Add:
            case ActionVerb.Damage:
            case ActionVerb.DamageArea:
            case ActionVerb.Aim:
            case ActionVerb.CancelAim:
            ExecuteStats(context, spec);
            break;
            // ---- world ----
            case ActionVerb.MarkTerrain:
            case ActionVerb.RevealArea:
            case ActionVerb.HideArea:
            case ActionVerb.SetVisibility:
            case ActionVerb.SaveGame:
            case ActionVerb.Autosave:
            case ActionVerb.LoadGame:
            case ActionVerb.DeleteSave:
            case ActionVerb.SaveCheckpoint:
            case ActionVerb.Parent:
            case ActionVerb.Unparent:
            case ActionVerb.SendMessage:
            case ActionVerb.PlaySound:
            case ActionVerb.Rebind:
            case ActionVerb.Bind:
            case ActionVerb.SaveBindings:
            case ActionVerb.LoadBindings:
            case ActionVerb.NextLevel:
            case ActionVerb.PlayMusic:
            case ActionVerb.LoopMusic:
            case ActionVerb.StopSound:
            case ActionVerb.StopMusic:
            case ActionVerb.FadeMusic:
            case ActionVerb.DuckMusic:
            case ActionVerb.SetVolume:
            case ActionVerb.Explode:
            case ActionVerb.PlayAnimation:
            case ActionVerb.PlayParticle:
            case ActionVerb.StopParticle:
            case ActionVerb.SetLightIntensity:
            case ActionVerb.SetLightRange:
            case ActionVerb.SetLightColor:
            case ActionVerb.EnableLight:
            case ActionVerb.DisableLight:
            case ActionVerb.ToggleLight:
            case ActionVerb.LoadScene:
            case ActionVerb.RestartScene:
            case ActionVerb.Quit:
            case ActionVerb.SpawnScene:
            case ActionVerb.AddScene:
            case ActionVerb.UnloadScene:
            case ActionVerb.Animate:
            case ActionVerb.Tween:
            ExecuteWorld(context, spec);
            break;
            default:
                if (warnedActions.Add(spec.Leftover))
                    Debug.Log("EventRuntime: action not supported yet: " + spec.Leftover);
                break;
        }
    }
}

using Misty;

/// <summary>
/// RTS orders (section 63 follow-up): selection, attack, gather, repair, queue, rally, place,
/// train, research, lift off, land and fly.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteOrders(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Select:
                ExecuteSelect(context, spec);
                break;
            case ActionVerb.Deselect:
                ExecuteDeselect(context, spec);
                break;
            case ActionVerb.Selected:
                ExecuteOnSelection(context, spec);
                break;
            case ActionVerb.AttackMove:
                StartAttackMoveOrder(context, spec);
                break;
            case ActionVerb.Attack:
                StartAttackOrder(context, spec);
                break;
            case ActionVerb.Gather:
                StartGatherOrder(context, spec);
                break;
            case ActionVerb.Repair:
                StartRepairOrder(context, spec);
                break;
            case ActionVerb.StopOrder:
                StopOrderVerb(context);
                break;
            case ActionVerb.HoldPosition:
                HoldPositionOrder(context);
                break;
            case ActionVerb.AddOrderToQueue:
                AddOrderToQueueVerb(context);
                break;
            case ActionVerb.ClearOrders:
                ClearOrdersVerb(context);
                break;
            case ActionVerb.SetRallyPoint:
                SetRallyPointVerb(context, spec);
                break;
            case ActionVerb.Place:
                ExecutePlace(context, spec);
                break;
            case ActionVerb.Train:
                ExecuteTrain(context, spec);
                break;
            case ActionVerb.CancelBuild:
                ExecuteCancelBuild(context, spec);
                break;
            case ActionVerb.CancelTraining:
                ExecuteCancelTraining(context, spec);
                break;
            case ActionVerb.Research:
                ExecuteResearch(context, spec);
                break;
            case ActionVerb.CancelResearch:
                ExecuteCancelResearch(context, spec);
                break;
            case ActionVerb.LiftOff:
                ExecuteLiftOff(context, spec);
                break;
            case ActionVerb.Land:
                ExecuteLand(context, spec);
                break;
            case ActionVerb.Fly:
                ExecuteFly(context, spec);
                break;
            default:
                break;
        }
    }
}

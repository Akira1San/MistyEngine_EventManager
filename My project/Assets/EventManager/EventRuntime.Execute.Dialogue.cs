using Misty;

/// <summary>
/// Text and visibility verbs (section 63 follow-up): show/hide text, print, show/hide
/// actors, groups and toggle.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteDialogue(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Hide:
            case ActionVerb.Show:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                    go.SetActive(spec.Verb == ActionVerb.Show);
                break;
            }
            case ActionVerb.ShowGroup:
            case ActionVerb.HideGroup:
                SetGroupVisible(spec.Thing, spec.Verb == ActionVerb.ShowGroup);
                break;
            case ActionVerb.Toggle:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                Text text = go.GetComponent<Text>();
                if (text != null)
                {
                    text.enabled = !text.enabled;
                    break;
                }
                go.SetActive(!go.activeSelf);
                break;
            }
            case ActionVerb.ShowText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("showtext"))
                        Debug.Log("EventRuntime: \"show text\" needs an actor named \"GameText\" with a Text component (or a Text on this sheet's actor)");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                {
                    if (!label.activeSelf)
                        label.SetActive(true);
                    text.enabled = true;
                    if (!string.IsNullOrEmpty(spec.Thing))
                        text.text = spec.Thing;
                }
                break;
            }
            case ActionVerb.HideText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("hidetext"))
                        Debug.Log("EventRuntime: \"hide text\" needs an actor named \"GameText\" with a Text component");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                    text.enabled = false;
                break;
            }
            case ActionVerb.Print:
                Debug.Log(spec.Thing);
                break;
            default:
                break;
        }
    }
}

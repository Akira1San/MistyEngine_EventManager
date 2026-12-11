using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of floating damage numbers (port of Flax
/// <c>Bridge/FlaxActions/FlaxActions.Hud.cs</c>, Task 37 F15): the pure list lives in
/// <see cref="DamageNumbers"/>, and this partial puts it on scene text labels.
///
/// <b>What a scene must hold:</b> text actors (a <c>Text</c> on the actor or a child) named by
/// <c>set DamageNumberLabels to "Damage1, Damage2, Damage3"</c>. One label per number, used in
/// list order; a label past the current count is hidden. The labels are world-space, so the
/// number sits over the victim instead of on a canvas.
///
/// <b>Opt-in:</b> off until a sheet runs <c>set DamageNumbers to 1</c>. The life and the rise are
/// globals too (<c>DamageNumberLifetime</c>, <c>DamageNumberRise</c> in metres), so a project
/// skins the look from data. Without a label pool the hits still happen; one warning says why
/// nothing is drawn.
/// </summary>
public partial class EventRuntime
{
    /// <summary>How far above the victim's feet a number pops, in metres (Flax's 2.0).</summary>
    private const double DamageNumberHeightOffset = 1.2;

    private readonly DamageNumbers damageNumbers = new DamageNumbers();

    /// <summary>The floating-number list, for tests and for a HUD that wants the same data.</summary>
    public DamageNumbers DamageNumbers { get { return damageNumbers; } }

    /// <summary>One authored label and the Text it draws through, kept so a frame does not
    /// search the scene again.</summary>
    private sealed class DamageLabelView
    {
        public GameObject Go;
        public Text Text;
    }

    private readonly Dictionary<string, DamageLabelView> damageLabelViews =
        new Dictionary<string, DamageLabelView>();

    /// <summary>A hit that took health pops one number over the victim. A hit that took none
    /// (absorbed by a shield) pops nothing.</summary>
    internal void RecordDamageNumber(object victim, CombatHit hit)
    {
        GameObject go = victim as GameObject;
        if (go == null || hit.Result.HealthLost <= 0)
            return;
        Vector3 at = go.transform.position;
        damageNumbers.Add(Variables, hit.Result.HealthLost, at.x, at.y + DamageNumberHeightOffset, at.z,
            hit.Critical);
    }

    /// <summary>Ages the numbers and paints the survivors into the authored label pool. Text and
    /// colour are written only when they change, and the unused tail of the pool is hidden, so a
    /// quiet tick costs almost nothing.</summary>
    private void TickDamageNumbers(double delta)
    {
        damageNumbers.Sync(Variables);
        damageNumbers.Step(delta);

        string[] names = DamageNumbers.Labels(Variables);
        if (!damageNumbers.Enabled || names.Length == 0)
        {
            if (damageNumbers.Enabled && warnedActions.Add("damage-labels"))
                Debug.Log("EventRuntime: `set DamageNumbers to 1` also needs `set DamageNumberLabels to \"Damage1, Damage2\"` — the scene names the labels that draw a hit.");
            HideDamageNumbers(names);
            return;
        }

        int live = damageNumbers.Live.Count;
        for (int i = 0; i < names.Length; i++)
        {
            DamageLabelView view = DamageLabel(names[i]);
            if (view == null)
                continue;
            if (i >= live)
            {
                if (view.Go.activeSelf)
                    view.Go.SetActive(false);
                continue;
            }
            DamageNumber number = damageNumbers.Live[i];
            if (view.Text.text != number.Text)
                view.Text.text = number.Text;
            view.Text.color = number.Critical
                ? new Color(1f, 0.82f, 0.25f, (float)number.Alpha)
                : new Color(1f, 1f, 1f, (float)number.Alpha);
            if (!view.Go.activeSelf)
                view.Go.SetActive(true);
            view.Go.transform.position = new Vector3(
                (float)number.X, (float)(number.Y + number.RiseOffset), (float)number.Z);
        }
    }

    private void HideDamageNumbers(string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            DamageLabelView view = DamageLabel(names[i]);
            if (view != null && view.Go.activeSelf)
                view.Go.SetActive(false);
        }
    }

    /// <summary>The authored label of that name, looked up once. A missing actor is remembered as
    /// missing, so a typo in the pool costs one scene search, not one a frame.</summary>
    private DamageLabelView DamageLabel(string name)
    {
        DamageLabelView view;
        if (damageLabelViews.TryGetValue(name, out view) && view != null && view.Go != null)
            return view;
        GameObject go = GameObject.Find(name);
        if (go == null)
        {
            damageLabelViews[name] = null;
            return null;
        }
        Text text = go.GetComponent<Text>();
        if (text == null)
            text = go.GetComponentInChildren<Text>();
        view = text != null ? new DamageLabelView { Go = go, Text = text } : null;
        damageLabelViews[name] = view;
        return view;
    }
}

using System;
using Game;
using Misty;

/// <summary>Which part of an actor's transform a value names.</summary>
public enum TransformField
{
    None,
    Position,
    Rotation,
    Scale,
}

/// <summary>
/// Transform read/write values (proposed transform task, 2026-12-22): `my position x`, `my rotation y`
/// (or `my pitch` / `my yaw` / `my roll`) and `my scale z` read and write the actor's transform
/// directly, next to the existing `move` / `look at` / `tween` words. Nothing here replaces a word
/// that already exists; direct writes are an extra path and are last-writer-wins.
///
/// Rotation is in degrees and uses the engine's heading convention: yaw 0 = +Z, positive yaw turns
/// right, `yaw = atan2(x, z) * 180 / PI`. Writing one axis keeps the other two by reading the
/// current euler angles first and writing the changed triple back through <c>Quaternion.Euler</c>.
/// A hidden or destroyed actor reads 0 and ignores writes.
/// </summary>
public static class TransformValues
{
    public static bool IsAxisWord(string word)
    {
        return string.Equals(word, "x", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "y", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "z", StringComparison.OrdinalIgnoreCase);
    }

    public static int AxisOf(string word)
    {
        if (string.Equals(word, "x", StringComparison.OrdinalIgnoreCase))
            return 0;
        if (string.Equals(word, "y", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (string.Equals(word, "z", StringComparison.OrdinalIgnoreCase))
            return 2;
        return -1;
    }

    public static bool IsFieldWord(string word)
    {
        return string.Equals(word, "position", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "rotation", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "scale", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsAngleAlias(string word)
    {
        return string.Equals(word, "pitch", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "yaw", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(word, "roll", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads a transform name: `position x`, `rotation y`, `scale z`, `pitch`, `yaw`,
    /// `roll`. Case and spacing are ignored.</summary>
    public static bool TryParseName(string name, out TransformField field, out int axis)
    {
        field = TransformField.None;
        axis = 0;
        if (string.IsNullOrEmpty(name))
            return false;
        string text = name.Trim().ToLowerInvariant();
        while (text.Contains("  "))
            text = text.Replace("  ", " ");
        switch (text)
        {
            case "position x": field = TransformField.Position; axis = 0; return true;
            case "position y": field = TransformField.Position; axis = 1; return true;
            case "position z": field = TransformField.Position; axis = 2; return true;
            case "rotation x": field = TransformField.Rotation; axis = 0; return true;
            case "rotation y": field = TransformField.Rotation; axis = 1; return true;
            case "rotation z": field = TransformField.Rotation; axis = 2; return true;
            case "scale x": field = TransformField.Scale; axis = 0; return true;
            case "scale y": field = TransformField.Scale; axis = 1; return true;
            case "scale z": field = TransformField.Scale; axis = 2; return true;
            case "pitch": field = TransformField.Rotation; axis = 0; return true;
            case "yaw": field = TransformField.Rotation; axis = 1; return true;
            case "roll": field = TransformField.Rotation; axis = 2; return true;
        }
        return false;
    }

    /// <summary>
    /// Reads a cross-actor transform name carried in one variable name: `Tank1's position x`,
    /// `other's yaw`, `position x of Tank1` or `yaw of Tank1`.
    /// </summary>
    public static bool TryParsePossessive(string text, out string actorName,
        out TransformField field, out int axis)
    {
        actorName = "";
        field = TransformField.None;
        axis = 0;
        if (string.IsNullOrEmpty(text))
            return false;
        string trimmed = text.Trim();
        int own = trimmed.IndexOf("'s", StringComparison.OrdinalIgnoreCase);
        if (own > 0)
        {
            string actor = trimmed.Substring(0, own).Trim();
            string rest = trimmed.Substring(own + 2).Trim();
            if (actor.Length > 0 && TryParseName(rest, out field, out axis))
            {
                actorName = actor;
                return true;
            }
        }
        int of = trimmed.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
        if (of > 0)
        {
            string head = trimmed.Substring(0, of).Trim();
            string actor = trimmed.Substring(of + 4).Trim();
            if (actor.Length > 0 && TryParseName(head, out field, out axis))
            {
                actorName = actor;
                return true;
            }
        }
        return false;
    }

    /// <summary>Reads one transform component. A null, hidden or destroyed actor reads 0.</summary>
    public static double Read(GameObject actor, TransformField field, int axis)
    {
        if (actor == null || !actor.activeInHierarchy)
            return 0;
        switch (field)
        {
            case TransformField.Position:
            {
                Vector3 p = actor.transform.position;
                return axis == 0 ? p.x : axis == 1 ? p.y : p.z;
            }
            case TransformField.Rotation:
            {
                Vector3 e = actor.transform.eulerAngles;
                return axis == 0 ? e.x : axis == 1 ? e.y : e.z;
            }
            case TransformField.Scale:
            {
                Vector3 s = actor.transform.localScale;
                return axis == 0 ? s.x : axis == 1 ? s.y : s.z;
            }
            default:
                return 0;
        }
    }

    /// <summary>Writes one transform component right away. A null, hidden or destroyed actor is a
    /// no-op. Rotation writes keep the other two axes by changing only the named euler angle.</summary>
    public static void Write(GameObject actor, TransformField field, int axis, double value)
    {
        if (actor == null || !actor.activeInHierarchy)
            return;
        float v = (float)value;
        switch (field)
        {
            case TransformField.Position:
            {
                Vector3 p = actor.transform.position;
                if (axis == 0) p.x = v; else if (axis == 1) p.y = v; else p.z = v;
                actor.transform.position = p;
                break;
            }
            case TransformField.Rotation:
            {
                Vector3 e = actor.transform.eulerAngles;
                if (axis == 0) e.x = v; else if (axis == 1) e.y = v; else e.z = v;
                actor.transform.eulerAngles = e;
                break;
            }
            case TransformField.Scale:
            {
                Vector3 s = actor.transform.localScale;
                if (axis == 0) s.x = v; else if (axis == 1) s.y = v; else s.z = v;
                actor.transform.localScale = s;
                break;
            }
        }
    }

    /// <summary>A readable spelling of one component, for warnings and docs.</summary>
    public static string Label(TransformField field, int axis)
    {
        string a = axis == 0 ? "x" : axis == 1 ? "y" : "z";
        switch (field)
        {
            case TransformField.Position: return "position " + a;
            case TransformField.Rotation: return "rotation " + a;
            case TransformField.Scale: return "scale " + a;
            default: return "";
        }
    }
}

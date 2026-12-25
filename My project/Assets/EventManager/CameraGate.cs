using System;

/// <summary>
/// The camera gate (optimization task 2, BGE-style state gate): a sheet whose actor is off screen
/// stops polling triggers and draining pushes until the actor comes back. Misty 0.5.4 has no
/// Renderer.isVisible and no bounds, so the test is the actor's position mapped through
/// Camera.main.WorldToViewportPoint with a margin.
///
/// Settings are globals, like the stealth ones: <c>CameraGate</c> (0/1, default 0 = off, so no
/// sheet changes until an options panel or a sheet turns it on), <c>CameraGateMargin</c> (0.15 of
/// the view), <c>CameraGateDistance</c> (0 = no limit, else metres in front of the camera). A
/// sheet's EventSheet <c>Always Active</c> box keeps it running everywhere; a <c>Gate Distance</c>
/// above 0 overrides the distance limit for that sheet. A sheet whose actor has no Renderer (logic
/// actor, zone, controller) and any scene with no Camera.main are never gated.
/// </summary>
public static class CameraGate
{
    public const string EnabledVariable = "CameraGate";
    public const string MarginVariable = "CameraGateMargin";
    public const string DistanceVariable = "CameraGateDistance";
    public const double DefaultMargin = 0.15;

    /// <summary>Whether a sheet runs this tick. <paramref name="viewX"/> and <paramref name="viewY"/>
    /// are Camera.main.WorldToViewportPoint of the actor (0..1 inside the view), and
    /// <paramref name="viewZ"/> is the distance in front of the camera (negative behind it).
    /// Pure so the harness can test the rule.</summary>
    public static bool ShouldRun(bool gateEnabled, bool alwaysActive, bool hasRenderer, bool hasCamera,
        double viewX, double viewY, double viewZ, double margin, double distanceLimit)
    {
        if (!gateEnabled || alwaysActive || !hasRenderer || !hasCamera)
            return true;
        if (viewZ <= 0)
            return false;
        if (viewX < -margin || viewX > 1 + margin || viewY < -margin || viewY > 1 + margin)
            return false;
        if (distanceLimit > 0 && viewZ > distanceLimit)
            return false;
        return true;
    }

    /// <summary>The view margin: a negative setting falls back to DefaultMargin, 0 is the exact view.</summary>
    public static double Margin(double setting)
    {
        return setting >= 0 ? setting : DefaultMargin;
    }

    /// <summary>A sheet's distance limit: its own `Gate Distance` when above 0, else the global
    /// `CameraGateDistance` (0 = no limit).</summary>
    public static double DistanceLimit(double perSheet, double global)
    {
        if (perSheet > 0)
            return perSheet;
        return global > 0 ? global : 0;
    }
}

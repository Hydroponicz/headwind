using Godot;

namespace Headwind;

/// <summary>
/// World orientation convention: north is -Z, east is +X.
/// Compass headings are degrees clockwise from north (0 = N, 90 = E).
/// </summary>
public static class Compass
{
    /// <summary>Unit vector on the XZ plane pointing toward a compass heading.</summary>
    public static Vector3 ToVector(float headingDegrees)
    {
        float r = Mathf.DegToRad(headingDegrees);
        return new Vector3(Mathf.Sin(r), 0f, -Mathf.Cos(r));
    }

    /// <summary>Compass heading (0..360) of a direction on the XZ plane.</summary>
    public static float FromVector(Vector3 direction)
    {
        float deg = Mathf.RadToDeg(Mathf.Atan2(direction.X, -direction.Z));
        return Mathf.PosMod(deg, 360f);
    }
}

using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

// The study and the street share the same paint, fittings and bind-space offsets.
internal static class ResidentPaint
{
    // Values used by mapmaker.wgsl in the spare hearth parameter.
    internal enum Trace { None, Stars, Eclipse, Iris, Sun }
    internal enum Surface { Skin, Cloth, Locks, Scalp, Porcelain, Bisque, Nacre, Fan }

    internal static Surface FaceSurface(OrchardLook look) =>
        look.Tide != null ? Surface.Nacre : look.Glaze == null ? Surface.Skin : Surface.Porcelain;

    internal static (string Skin, string Ink) Tones(OrchardCast roster, OrchardLook look)
    {
        if (look.Tide is { } tide)
        {
            var river = roster.Soundings[tide];
            return (river.Skin, river.Ink);
        }
        if (look.Fleece is { } fleece)
        {
            var coat = roster.Fleeces[fleece];
            return (coat.Skin, coat.Ink);
        }
        string skin = look.Glaze is { } glaze ? roster.Porcelain[glaze].Skin : roster.Faces[look.Face].Skin;
        return (skin, look.Skeletal ? "" : roster.Inks[look.Ink]);
    }

    // Dye the plate in linear light. In the exposed skin slot, transfer
    // the colour from the original wearer's skin to this head's tone.
    internal static Color Dye(string target, string ground = "#ffffff", string? skin = null)
    {
        static float Linear(string hex, int i)
        {
            var channel = Convert.ToByte(hex.Substring(i, 2), 16) / 255f;
            return channel <= .04045f ? channel / 12.92f : MathF.Pow((channel + .055f) / 1.055f, 2.4f);
        }
        // Let a little of the cheek colour through the whiskers at their roots.
        float Ratio(int i) => skin == null ? Linear(target, i) / Linear(ground, i)
            : .93f * Linear(target, i) + .07f * Linear(skin, i);
        return new Color(Ratio(1), Ratio(3), Ratio(5), 1);
    }

    internal static JointOverride Spread(uint joint, float radians) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, radians),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1f, Weight: 1f);

    internal static JointOverride Turn(uint joint, float yaw, float tilt, bool tall) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromYawPitchRoll(yaw, 0, tilt),
        // Distribute the optional 32 mm fitting across two joints in bind metres.
        OverrideTranslation: tall, Translation: Vector3.UnitY * .016f,
        OverrideScale: false, Scale: 1f, Weight: 1f);
}

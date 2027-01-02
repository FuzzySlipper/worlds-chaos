using Rusty.Engine;

namespace Chaos.Field;

/// <summary>The joints of a hand built into a weapon's model. Only the cottage study's models have them: the player's
/// weapons are the weapon alone, held by arms that play clips, so these overrides are dropped there.</summary>
internal static class HeldJoints
{
    private const uint Missing = uint.MaxValue;

    internal static uint Hand(ReadOnlySpan<AnimationJointInfo> rig, string name)
    {
        for (int i = 0; i < rig.Length; i++)
            if (rig[i].Id == name) return (uint)i;
        return Missing;
    }

    /// <summary>The overrides for joints the model has, in <paramref name="kept"/>.</summary>
    internal static ReadOnlyMemory<JointOverride> Parts(ReadOnlyMemory<JointOverride> pose, JointOverride[] kept)
    {
        int count = 0;
        foreach (JointOverride joint in pose.Span)
            if (joint.Joint != Missing) kept[count++] = joint;
        return kept.AsMemory(0, count);
    }
}

using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>One per rifle, so switching to the other gun leaves this blade in place.</summary>
internal sealed class RifleHandling
{
    internal RifleBayonet Bayonet { get; }
    internal RifleMelee Melee { get; }

    internal static Vector3 Heel(bool flintlock) => new(0, -.068f, flintlock ? .4074f : .3812f);

    internal RifleHandling(ReadOnlyMemory<AnimationJointInfo> rig, bool flintlock)
    {
        Vector3 muzzle = flintlock ? FlintlockShot.RifleMuzzle : CarbineShot.Muzzle;
        Bayonet = new(rig, muzzle);
        Melee = new(rig, muzzle, Heel(flintlock));
    }

    internal float Thumb(float aim) => aim * (1 - (Bayonet.Active ? Bayonet.Reach : Melee.Active ? Melee.Drive : 0));

    // Always supply the blade's visibility. During a stroke or a fitting
    // this also owns the hands, in place of the firing and reloading pose.
    internal int Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold, float guard)
    {
        if (Bayonet.Active)
        {
            Bayonet.Pose(joints, glove, hold);
            return 2 + SupportGlove.Count;
        }
        joints[0] = Bayonet.Rest;
        if (!Melee.Active && guard == 0) return 1;
        Melee.Pose(joints[1..], glove, hold, guard);
        return 1 + RifleMelee.JointCount;
    }
}

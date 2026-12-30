using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;

namespace Chaos.Voxels;

// Only the previews belong here. The district catalogue, the road network
// and the houses they place are normal country content.
internal enum BuildingStudy { Off, Cottage, SupplyBarn, Showcase, TownBlock }

internal sealed partial class ChaosVoxelCountry
{
    internal BuildingStudy Study { get; private set; }
    internal ChaosCottage? Cottage { get; private set; }
    internal Vector3 RangeBarnWorld { get; private set; }

    internal ChaosCottage StartCottage()
    {
        if (Cottage == null) PreviewCottage(null);
        return Cottage!;
    }

    internal void PreviewCottage(CottagePlan? plan, CottageComparison? comparison = null)
    {
        StopStudy();
        Study = BuildingStudy.Cottage;
        Cottage = new ChaosCottage(engine, land, originX, originZ, plan, comparison);
        atmosphere.Harbour = Cottage.Harbour ?? PorteLanding.Find(land, frozen: false);
        SetTownsSuppressed(Cottage.Harbour != null);
        RefreshGrassExclusions(originX, originZ);
        trees?.RefreshWideClearing(Cottage.ClearingX, Cottage.ClearingZ);
        Cottage.ShowClosedDoor(originX, originZ);
    }

    internal void StartSupplyBarn(Vector3 firingPoint)
    {
        if (Study == BuildingStudy.SupplyBarn) return;
        StopStudy();
        Study = BuildingStudy.SupplyBarn;
        var (boxes, centre) = ChaosStructures.BuildRangeSupplyBarn(land, firingPoint);
        RangeBarnWorld = centre;
        land.Structures.SetRangeBoxes(boxes);
        RebuildRingsAround(centre.X, centre.Z);
    }

    internal ChaosBuildingShowcase StartShowcase()
    {
        if (Study != BuildingStudy.Showcase)
        {
            StopStudy();
            Study = BuildingStudy.Showcase;
        }
        return buildingShowcase;
    }

    internal void StartTownBlock(TownWalk block)
    {
        StopStudy();
        Study = BuildingStudy.TownBlock;
        ClearForTown(block);
    }

    // Always remove both the appearance and the data that can generate it
    // again on the next ring fill. Never erase the player's terrain edits.
    internal void StopStudy()
    {
        var prior = Study;
        Study = BuildingStudy.Off;
        switch (prior)
        {
            case BuildingStudy.Cottage when Cottage is { } old:
                engine.Graphics.PublishSnapshot([]);
                Cottage = null;
                old.Dispose();
                atmosphere.Harbour = PorteLanding.Find(land, frozen: false);
                SetTownsSuppressed(false);
                trees?.RefreshWideClearing(old.ClearingX, old.ClearingZ);
                RefreshGrassExclusions(originX, originZ);
                break;
            case BuildingStudy.SupplyBarn:
                land.Structures.SetRangeBoxes([]);
                RebuildRingsAround(RangeBarnWorld.X, RangeBarnWorld.Z);
                RangeBarnWorld = default;
                break;
            case BuildingStudy.Showcase:
                buildingShowcase.Clear(RebuildRingsAround);
                break;
            case BuildingStudy.TownBlock:
                ClearForTown(null);
                break;
        }
    }
}

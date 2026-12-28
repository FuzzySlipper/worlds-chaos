using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Towns.Blocks;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// A temporary full-scale model in the valley. Share the meshes of repeated
// houses, without writing the mock town into the land or its edit history.
internal sealed partial class TownWalk : IDisposable
{
    private readonly IEngineContext engine;
    private readonly ChaosVoxelCountry country;
    private readonly List<IDisposable> owned = [];
    private readonly Dictionary<string, Appearance> looks = [];
    private readonly Dictionary<ShiftMesh, Appearance> fittings = [];
    private readonly List<(int Start, ShiftMotion Motion, Vector3 Position, Quaternion Turn)> motion = [];
    private readonly ChaosCottagePalette paint;
    private readonly List<(Appearance Look, Vector3 Position, Quaternion Turn, Vector3 Scale)> models = [];
    private readonly List<(Vector3 Low, Vector3 High)> solids = [];
    private readonly AppearanceFact[] facts;
    private long lastX = long.MinValue, lastZ = long.MinValue;
    internal CharacterObstacle[] Obstacles { get; }
    internal Vector3 Base { get; }
    internal Vector3 Extent { get; }
    internal Vector3 Entry { get; }
    internal TownSketch Sketch { get; }

    internal TownWalk(IEngineContext engine, ChaosVoxelCountry country, TownSketch sketch, ChaosBuildingLibrary library,
        CottageRules cottages, BuildingStyles styles, Vector3 origin)
    {
        this.engine = engine;
        this.country = country;
        Sketch = sketch;
        var town = sketch.Town;
        float side = sketch.Side;
        Extent = new(sketch.Columns * side, 0, sketch.Rows * side);
        // Only the sample location is levelled. Preserve the relief from
        // Worlds on top, including the ramp between adjacent blocks.
        float height = origin.Y;
        foreach (var g in town.Shape.Cells)
        {
            var centre = town.MiddleOf(g.Cell);
            for (float u = -side / 2; u <= side / 2; u += 2)
                for (float v = -side / 2; v <= side / 2; v += 2)
                    height = Math.Max(height, (float)country.Land.HeightAt(origin.X + centre.X + u, origin.Z + centre.Z + v) - g.Height + .5f);
        }
        Base = new(origin.X, MathF.Ceiling(height * 4) / 4, origin.Z);
        Entry = Base + town.Plan.WaysIn.Where(w => MathF.Abs(w.At.Feet.Z) < .01f)
            .OrderBy(w => MathF.Abs(w.At.Feet.X - (sketch.EntryColumn + .5f) * side)).First().At.Feet + new Vector3(0, .06f, 1.3f);
        var catalogue = town.Houses.Select(h => h.House.Name).Distinct().Where(k => k.StartsWith("home/"))
            .Select(k => new CottageNeighbour(cottages.Plan(k[5..]), 0)).ToArray();
        bool porte = sketch.Set == "winter_porte" && catalogue.Any(n => n.Home.Porte);
        paint = Keep(new ChaosCottagePalette(engine, (int)(Base.X * 16), (int)(Base.Y * 16), (int)(Base.Z * 16),
            cottages.Plan(cottages.Reference), new(0, 0, catalogue)));
        try
        {
            foreach (var g in town.Shape.Cells)
            {
                var cell = g.Cell;
                var centre = town.MiddleOf(cell);
                var block = town[cell];
                var source = sketch.Catalogue.Blocks[block.Block.Name];
                string key = "base/" + block.Block.Name + "/" + block.Turning;
                var foot = centre - new Vector3(side / 2, 0, side / 2);
                if (!looks.ContainsKey(key))
                {
                    int per = sketch.Side <= 32 ? 8 : 4;
                    int n = sketch.Side * per;
                    // A stone skirt is separate from the thin top surface.
                    uint[] top=new uint[n*n];
                    for(int x=0;x<n;x++)
                    for(int z=0;z<n;z++)
                    {
                        var point=new Vector2((x+.5f)/per,(z+.5f)/per);
                        char? mark=block.GroundAt(point);
                        var material=mark switch
                        {
                            'r'=>ChaosTerrainMaterial.RoadCobble,'p'=>ChaosTerrainMaterial.Limestone,
                            'f'=>x%per<per/3?ChaosTerrainMaterial.Grass:ChaosTerrainMaterial.Soil,'g'=>ChaosTerrainMaterial.Grass,
                            'w'=>ChaosTerrainMaterial.Water,_=>ChaosTerrainMaterial.RoadDirt
                        };
                        // A dark stone gutter makes each turn readable on foot.
                        if(mark=='r')
                        {
                            // Three courses per metre, bound with a darker
                            // transverse stone every few courses.
                            int row=z/3, sett=(x+row%2*3)/6;
                            if((sett+row*3)%5==0)material=ChaosTerrainMaterial.Limestone;
                            if((row%7==0 && z%3==0) || Edge(1,0)||Edge(-1,0)||Edge(0,1)||Edge(0,-1))
                                material=ChaosTerrainMaterial.Granite;
                        }
                        if(mark=='p' && (z%per==0|| (x+(z/per%2)*(per/2))%(per*2)==0))
                            material=ChaosTerrainMaterial.RoadCobble;
                        top[z*n+x]=(uint)material;
                        bool Edge(int u,int v) => x+u>=0&&x+u<n&&z+v>=0&&z+v<n &&
                            block.GroundAt(point+new Vector2(u,v)/per)!='r';
                    }
                    Mesh(key,n,1,n,1f/per,top,country.Palette.Bindings);
                }
                float skin = sketch.Side <= 32 ? .125f : .25f;
                Place(key, foot - Vector3.UnitY * skin);
                Box(StoneDark, foot + new Vector3(0, -10, 0), new(side, 10 - skin, side));
                Solid(foot - Vector3.UnitY * 10, foot + new Vector3(side, 0, side));
                if (sketch.Quarter != null && porte)
                {
                    foreach (var edge in Enum.GetValues<BlockSide>())
                    {
                        if (town.Shape[cell.Beside(edge)] != null) continue;
                        var corner = centre + Vector3.Transform(new Vector3(-side / 2, 0, -side / 2), Rotation((int)edge));
                        QuayWall(corner, (int)edge, (int)side, 10);
                    }
                }
                foreach (var item in source.Props)
                {
                    var at = town.Stands(cell, new(item.X, 0, item.Z), item.Facing * MathF.PI / 2);
                    YardProp(item.Kind, at.At, TownSketch.Facing(at.Yaw), porte && source.Zone == "market");
                }
            }
            foreach (var step in town.Steps)
            {
                int count = (int)MathF.Ceiling(step.Rise / .1875f);
                var forward = new Vector3(MathF.Sin(step.Yaw), 0, -MathF.Cos(step.Yaw));
                if (porte)
                    StepLights(step.Foot + forward * step.Run, step.Width, step.Rise, forward);
                var size = TownSketch.Facing(step.Yaw) % 2 == 0
                    ? new Vector3(step.Width, 0, step.Run / count) : new Vector3(step.Run / count, 0, step.Width);
                for (int i = 0; i < count; i++)
                {
                    var low = step.Foot + forward * ((i + .5f) * step.Run / count) - size / 2;
                    var end = low + size + Vector3.UnitY * (step.Rise * (i + 1) / count);
                    if (porte)
                    {
                        float tread = end.Y - low.Y;
                        Box(WharfStone, low, end - low - Vector3.UnitY * .05f);
                        Box(Salt, low + Vector3.UnitY * (tread - .05f) - Vector3.Max(forward, Vector3.Zero) * .035f,
                            size + Vector3.Abs(forward) * .035f + Vector3.UnitY * .05f);
                    }
                    else Box(i % 2 == 0 ? SlateFlag : Flagstone, low, end - low);
                    Solid(low, end);
                }
            }
            foreach (var wall in town.Plan.Walls)
            {
                for (int j = 1; j < wall.Line.Count; j++)
                {
                    var a = wall.Line[j - 1]; var b = wall.Line[j];
                    var thick = Vector3.Abs(a - b).X < .01f ? Vector3.UnitX : Vector3.UnitZ;
                    var low = Vector3.Min(a, b) - thick * .1f;
                    var size = Vector3.Abs(a - b) + thick * .2f + Vector3.UnitY * wall.Height;
                    if (porte)
                    {
                        // The terraces rise southwards, so the exposed face is north.
                        QuayWall(Vector3.Min(a, b) + Vector3.UnitY * wall.Height, 0,
                            (int)MathF.Round(Vector3.Distance(a, b)), wall.Height);
                    }
                    else
                    {
                        Box(Stone, low, size);
                        Box(Flagstone, low + Vector3.UnitY * (wall.Height - .12f) - thick * .04f, Vector3.Abs(a - b) + thick * .28f + Vector3.UnitY * .12f);
                    }
                    Solid(low, low + size);
                }
            }
            var homes = new Dictionary<string, (CottageProof Proof, ShiftMotion? Motion)>();
            foreach (var h in town.Houses)
            {
                string key = h.House.Name;
                if (!looks.ContainsKey(key))
                {
                    var parts = key.Split('/');
                    if (parts[0] == "home")
                    {
                        var home = cottages.Plan(parts[1]);
                        var proof = ChaosCottage.Prove(home);
                        homes[key] = (proof, home.HasMotion ? new ShiftMotion(home) : null);
                        House(key, proof.Model, proof.Paint, paint.Bindings, proof);
                    }
                    else House(key, library.GetOrBuildVariant(parts[1], parts.Length == 3 ? parts[2] : null),
                        library.Palettes.GetOrDefault(styles.Sets[sketch.Set].Palette), country.Palette.Bindings, null);
                }
                int facing = TownSketch.Facing(h.Yaw);
                float w = h.House.Size.X, d = h.House.Size.Y;
                var half = (facing % 2 == 0 ? new Vector3(w, 0, d) : new Vector3(d, 0, w)) * .5f;
                int front = 0;
                if (key.StartsWith("model/"))
                {
                    var k = key.Split('/');
                    front = library.Get(k[1]).Meta.Front switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 };
                }
                int turn = (facing - front + 4) % 4;
                var from = front % 2 == 0 ? new Vector3(w, 0, d) : new Vector3(d, 0, w);
                var rotation = Rotation(turn);
                var corner = h.Foot - Vector3.Transform(from * .5f, rotation);
                Place(key, corner, turn);
                if (homes.TryGetValue(key, out var data) && data.Motion is { } movement)
                {
                    var zero = new Vector3(data.Proof.ZeroX, 0, data.Proof.ZeroZ) * ChaosCottage.VoxelSize;
                    motion.Add((models.Count, movement, corner + Vector3.Transform(zero, rotation), rotation));
                    foreach (var part in movement.Pose(0))
                    {
                        var mesh = part.Mesh;
                        if (!fittings.TryGetValue(mesh, out var appearance))
                        {
                            string piece = "fitting/" + fittings.Count;
                            Mesh(piece, mesh.Width, mesh.Height, mesh.Depth, mesh.PitchCells * ChaosCottage.VoxelSize, mesh.Cells, paint.Bindings);
                            appearance = looks[piece];
                            fittings[mesh] = appearance;
                        }
                        models.Add((appearance, corner, rotation, Vector3.One));
                    }
                }
                Solid(h.Foot - half, h.Foot + half + Vector3.UnitY * h.House.Height);
            }
            facts = new AppearanceFact[models.Count];
            Obstacles = new CharacterObstacle[solids.Count];
            Rebase();
        }
        catch { Dispose(); throw; }
    }

    internal (Vector3 Min, Vector3 Max)[] ClearingStrips()
    {
        var margin = new Vector3(2, 40, 2);
        if (Sketch.Quarter == null) return [(Base - margin, Base + Extent + margin)];
        List<(Vector3, Vector3)> strips = [];
        int s = Sketch.Side;
        for (int z = 0; z < Sketch.Rows; z++)
        for (int x = 0; x < Sketch.Columns;)
        {
            int left = x++;
            if (Sketch.Town.Shape[new Cell(left, z)] == null) continue;
            while (x < Sketch.Columns && Sketch.Town.Shape[new Cell(x, z)] != null) x++;
            strips.Add((Base + new Vector3(left * s, 0, z * s) - margin,
                Base + new Vector3(x * s, 0, (z + 1) * s) + margin));
        }
        return [.. strips];
    }

    private void House(string key, ChaosBuilding b, ChaosBuildingPalette palette, VoxelSceneMaterialBinding[] bindings, CottageProof? cottage)
    {
        uint[] slots = b.ResolveSlotTable(palette);
        uint[] cells = new uint[b.Grid.Length];
        // Building files advance one storey at a time. Engine cube
        // meshes advance up the column before moving south.
        for (int z = 0; z < b.SizeZ; z++)
            for (int y = 0; y < b.SizeY; y++)
                for (int x = 0; x < b.SizeX; x++) cells[x + b.SizeX * (y + b.SizeY * z)] = slots[b.At(x, y, z)];
        if (cottage != null)
        {
            for (int z = 0; z < ChaosCottage.DoorDepth; z++)
                for (int y = 0; y < ChaosCottage.DoorHeight; y++)
                    for (int x = 0; x < ChaosCottage.DoorWidth; x++)
                    {
                        uint slot = cottage.Leaf[x + ChaosCottage.DoorWidth * (y + ChaosCottage.DoorHeight * z)];
                        if (slot != 0) cells[cottage.ZeroX - 11 + x + b.SizeX * (y + 3 + b.SizeY * (cottage.ZeroZ - 40 + z))] = slot;
                    }
        }
        Mesh(key, b.SizeX, b.SizeY, b.SizeZ, b.CubeSize, cells, bindings);
    }

    private T Keep<T>(T item) where T : IDisposable { owned.Add(item); return item; }
    private void Mesh(string key, int x, int y, int z, float pitch, uint[] cells, VoxelSceneMaterialBinding[] bindings)
    {
        var mesh=Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(new((uint)x,(uint)y,(uint)z),
            pitch, default,cells,bindings){CornerOcclusion=ChaosCottagePalette.CornerShade,Relief=true}));
        looks[key]=Keep(engine.Graphics.CreateMeshAppearance(mesh));
    }
    private static Quaternion Rotation(int facing) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing * MathF.PI / 2);
    private void Place(string key, Vector3 at, int facing = 0) => models.Add((looks[key], at, Rotation(facing), Vector3.One));
    private void Box(uint slot, Vector3 at, Vector3 size)
    {
        string key = "box/" + slot;
        if (!looks.ContainsKey(key)) Mesh(key, 1, 1, 1, 1, [slot], paint.Bindings);
        models.Add((looks[key], at, Quaternion.Identity, size));
    }
    private void Solid(Vector3 low, Vector3 high) => solids.Add((low, high));

    internal void Rebase()
    {
        if (lastX == country.OriginX && lastZ == country.OriginZ) return;
        lastX = country.OriginX;
        lastZ = country.OriginZ;
        var anchor = Base - new Vector3(lastX, 0, lastZ);
        for (int i = 0; i < models.Count; i++)
        {
            var m = models[i];
            facts[i] = new(901_000UL + (ulong)i, false, 0, new(anchor + m.Position, m.Turn, m.Scale), m.Look, true, RenderLayer.Scene);
        }
        for (int i = 0; i < solids.Count; i++)
            Obstacles[i] = new(903_000UL + (ulong)i, new(anchor, Quaternion.Identity, Vector3.One), solids[i].Low, solids[i].High, true, Vector3.Zero, Vector3.Zero);
    }
    internal void Present(double seconds = 0)
    {
        Rebase();
        var anchor = Base - new Vector3(lastX, 0, lastZ);
        foreach (var m in motion)
        {
            var parts = m.Motion.Pose(seconds);
            for (int j = 0; j < parts.Count; j++)
            {
                var part = parts[j];
                var at = anchor + m.Position + Vector3.Transform(part.Corner * ChaosCottage.VoxelSize, m.Turn);
                facts[m.Start + j] = new(901_000UL + (ulong)(m.Start + j), false, 0,
                    new(at, m.Turn * part.Turn, part.Scale), models[m.Start + j].Look, true, RenderLayer.Scene);
            }
        }
        engine.Graphics.PublishSnapshot(facts);
    }
    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
        owned.Clear();
    }
}

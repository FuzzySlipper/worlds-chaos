using System.Text.Json;
using System.Text.Json.Serialization;
using Chaos.Buildings;
using Chaos.Field;
using Chaos.Residents;
using RustyWorlds.Residents;
using Chaos.Range;
using Chaos.Saving;
using Chaos.World;
using RustyWorlds.Actors;

namespace Chaos;

/// <summary>
/// Source-generated System.Text.Json metadata for browser/WASM and NativeAOT builds where
/// reflection-based JSON serialization is disabled (<c>JsonSerializerIsReflectionEnabledByDefault = false</c>).
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    Converters = [typeof(JsonStringEnumConverter<AdultAge>), typeof(JsonStringEnumConverter<MeansBand>)])]
[JsonSerializable(typeof(CottageRules))]
[JsonSerializable(typeof(BuildingStyles))]
[JsonSerializable(typeof(ResidentWardrobe))]
[JsonSerializable(typeof(OrchardCast))]
[JsonSerializable(typeof(Dictionary<string, OrchardFrame>))]
[JsonSerializable(typeof(OrchardCast.Soldier[]))]
[JsonSerializable(typeof(OrchardCast.Operator[]))]
[JsonSerializable(typeof(TradeCatalogueDocument))]
[JsonSerializable(typeof(NameCatalogueDocument))]
[JsonSerializable(typeof(PlacePeopleSpec))]
[JsonSerializable(typeof(DrawnPerson))]
[JsonSerializable(typeof(DrawnPerson[]))]
internal sealed partial class ChaosWebJson : JsonSerializerContext;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    Converters = [typeof(JsonStringEnumConverter<Hands>)])]
[JsonSerializable(typeof(WeaponSpec[]))]
[JsonSerializable(typeof(IReadOnlyList<WeaponSpec>))]
[JsonSerializable(typeof(SoldierBlowSpec[]))]
[JsonSerializable(typeof(IReadOnlyList<SoldierBlowSpec>))]
[JsonSerializable(typeof(SoldierMoveTiming[]))]
[JsonSerializable(typeof(LivingTuning))]
[JsonSerializable(typeof(SpellBook))]
internal sealed partial class ChaosTuningJson : JsonSerializerContext;

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(ChaosSavedGame))]
[JsonSerializable(typeof(ChaosSave))]
internal sealed partial class ChaosSaveJson : JsonSerializerContext;

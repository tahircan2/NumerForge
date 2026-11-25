using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// Runtime access to the single source of truth: ai/rag/knowledge/*.json (AGENTS.md §1).
/// The editor reads the files in place, so a JSON edit is live on the next Play.
/// Player builds read the copies GameDataBuildStep places in Resources/GameData at build time.
/// Every gameplay number (costs, stats, times, tech effects, operation rules, combat coefficients)
/// comes from here; C# code must not keep its own copy.
/// </summary>
public static class GameData
{
    public const string KnowledgeFolder = "ai/rag/knowledge";
    public const string ResourcesFolder = "GameData";
    public static readonly string[] FileNames = { "units", "buildings", "technologies", "operations", "game_constants", "hypotheses" };
    public const string BotFolder = "ai/bot";
    public const string BotProfilesFile = "bot_profiles";

    private static string contentFingerprint;
    public static string ContentFingerprint { get { EnsureLoaded(); return contentFingerprint; } }

    private static string HashContent(string[] sources)
    {
        var text = new StringBuilder();
        foreach (var source in sources)
        {
            // TextAsset/editor line endings and BOM must not produce different gameplay contracts.
            string normalized = source.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace("\r", "\n");
            text.Append(normalized.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(normalized);
        }
        using var sha = SHA256.Create();
        return "SSOT_SHA256_v1:" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
    }

    [Serializable]
    public class UnitDef
    {
        public string name;
        public ResourceCost cost;
        public int populationCost;
        public int hp;
        public int baseDamage;
        public int armor;
        public float speed;
        public float attackRange;
        public float attackCooldown;
        public int visionRadius;
        public float trainTime;
        public int baseValue;
        public string trainedAt;
        public int minAge;
        public string[] counters;
        public string[] weaknesses;
        public string description;
    }

    [Serializable]
    public class BuildingDef
    {
        public string name;
        public ResourceCost cost;
        public int hp;
        public int armor;
        public float buildTime;
        public int visionRadius;
        public int footprintTiles;
        public int minAge;
        public string[] prerequisites;
        public string[] produces;
        public bool isStartingBuilding;
        public int populationBonus;
        public bool renewableFood;     // legacy farm rule: its food never runs out
        public int foodCapacity;       // a farm field's food per sowing
        public int reseedWood;         // wood to re-sow an empty farm field
        public float reseedSeconds;    // sowing time before the field yields again
        public int maxGatherers;       // workers that can work one farm at once
        public float gatherYield = 1f; // share of the normal gather amount a farm delivers
        public int arrowDamage;
        public float arrowRange;
        public float arrowIntervalSeconds;
        public int arrowsPerGarrisoned;
        public int garrisonCapacity;
        public string description;
    }

    [Serializable]
    public class TechEffect
    {
        public string target;   // unit type name, "Military" (every non-Worker unit) or "Economy"
        public string stat;
        public float add;
        public float multiply;
    }

    [Serializable]
    public class TechDef
    {
        public string id;
        public string type;     // "age" or "technology"
        public string key;
        public string name;
        public string[] aliases;
        public int age;
        public string[] prerequisites;  // BuildingType names (must own one) or technology keys (must be researched)
        public ResourceCost cost;
        public float researchTime;
        public int populationCap;
        public TechEffect[] effects;
        public string description;

        public bool IsAge => type == "age";
    }

    [Serializable]
    public class OperationDef
    {
        public string type;     // "operation"; "macro" entries are MacroDef
        public string name;
        public int age;
        public int essenceCost;
        public float cooldown;
        public float range;
        public string target;   // "friendly" or "enemy"
        public int paramMin;
        public int paramMax;
        public float durationSeconds;
        public float revealSeconds;
        public float radius;
        public string description;
    }

    // T3.3 goal-level macro: the host compiles it into plain actions and picks units, target and tile itself.
    [Serializable]
    public class MacroDef
    {
        public string type;
        public string name;
        public string[] units;            // own unit types that join an attack macro
        public int maxUnits;
        public string[] targetBuildings;  // known enemy building types to attack, in preference order
        public string build;              // building an expand macro places at a host-chosen tile
        public int workers;               // workers an expand macro trains
        public string description;
    }

    [Serializable]
    public class CarryCapacity
    {
        public int food;
        public int wood;
        public int gold;
    }

    [Serializable]
    public class CombatConstants
    {
        public float counterBonus;
        public float counterPenalty;
        public float valueBase;
        public float valueStep;
        public int minDamage;
        public float combatRevealSeconds;
        public float siegeVsBuildingMultiplier;
        public float siegeVsUnitMultiplier;
        public float leashRadius;
        public float shieldWallRadius;
        public int shieldWallMinNeighbours;
        public int shieldWallArmorBonus;
        public float shieldWallRangedMultiplier;
        public float chargeMinDistance;
        public float chargeMultiplier;
        public float flankMultiplier;
    }

    [Serializable]
    public class WeatherEffect
    {
        public string weather;
        public float moveMultiplier;
        public float rangedHitChance;
        public float rangedRangeMultiplier;
        public float visionMultiplier;
        public float foodGatherMultiplier;
        public float woodGatherMultiplier;
        public float goldGatherMultiplier;
        public float operationDurationMultiplier;
        public float operationCooldownMultiplier;
        public float operationCostMultiplier;
    }

    [Serializable]
    public class ObeliskProofConstants
    {
        public float firstEventDelaySeconds;
        public float eventIntervalSeconds;
        public float eventDurationSeconds;
        public int targetMin;
        public int targetMax;
        public float zoneRadius;
        public float holdSeconds;
        public int proofsToWin;
    }

    [Serializable]
    public class GameConstants
    {
        public ObeliskProofConstants obeliskProof;
        public ResourceCost startingResources;
        public int startingEssence;
        public CarryCapacity carryCapacity;
        public float gatherIntervalSeconds;
        public int gatherAmountPerTick;
        public float resourceRetargetRadius;
        public int observatoryEssenceAmount;
        public float observatoryEssenceIntervalSeconds;
        public int essenceStorageCap;
        public int obeliskEssenceAmount;
        public float obeliskEssenceIntervalSeconds;
        public int productionQueueLimit;
        public float demolishRefundRatio;
        public float enemyUnitMemorySeconds; // how long a player (and their AI adviser) remembers an enemy unit seen in fog
        public int populationCeiling;
        public float weatherDurationMinSeconds;
        public float weatherDurationMaxSeconds;
        public float weatherTransitionSeconds;
        public WeatherEffect[] weatherEffects;
        public CombatConstants combat;
        public AdvisorConstants advisor;
    }

    /// <summary>AI adviser signal thresholds (ProactiveAlertService); advice tuning, not gameplay rules.</summary>
    [Serializable]
    public class AdvisorConstants
    {
        public float battleQuietSeconds;
        public int battleMinDeaths;
        public float underAttackSeconds;
        public float enemyArmyDestroyedSeconds;
        public float armyAdvantageRatio;
        public int earlyEconomyWorkers;
        public int surplusStock;
        public float incomeWindowSeconds;
        public float planStaleSeconds;
    }

    [Serializable]
    public class BotDifficulty
    {
        public string name;
        public string label;
        public float decisionSeconds;
        public float strategistSeconds;
        public int workerTarget;
        public int maxHouses;
        public int maxTowers;         // watchtowers built near the Town Center from Age II (0 = never)
        public int maxFarms;          // farms built once wild food is gone (0 = never)
        public int waveSize;
        public float waveCooldownSeconds;
        public bool counterComposition;
        public float tacticSeconds;   // 0 = no tactical layer (no micro)
        public float retreatHealth;   // HP fraction below which an army unit falls back
        public float scoutSeconds;    // match time of the early scout; 0 = none
        public float rescoutSeconds;  // AR-Q15: a Scout unit revisits the enemy base this often; 0 = never
        public bool llmStrategist;    // LLM Komutan: the AI service picks the posture, rule-based on failure
        public float postureHoldSeconds; // LLM Komutan: a model-chosen switch is kept this long before the model is asked again
        public string[] postures;
    }

    [Serializable]
    public class BotPosture
    {
        public string name;
        public string label;
        public int workerDelta;
        public int[] gatherShare;     // worker split Food / Wood / Gold (relative weights)
        public string[] buildOrder;
        public string[] unitMix;
        public bool attacks;
        public bool advanceAge;
        public bool research;
        [NonSerialized] public BuildingType[] Builds;
        [NonSerialized] public UnitType[] Units;
    }

    [Serializable]
    public class BotProfileSet
    {
        public BotDifficulty[] difficulties;
        public BotPosture[] postures;
    }

    /// <summary>A match modifier (hypotheses.json): multipliers on a few global stats, applied to both players by <see cref="MatchModifiers"/>.</summary>
    [Serializable]
    public class HypothesisDef
    {
        public string id, name, nameTr, description, descriptionTr;
        public float production = 1f, gather = 1f, vision = 1f, unitSpeed = 1f, unitHp = 1f, nodeAmount = 1f;
        public int startFood, startWood, startGold;
    }

    [Serializable]
    private class ArrayWrapper<T>
    {
        public T[] items;
    }

    /// <summary>Dev/editor-only demo multiplier for training, construction and research timers (K2). Always 1 in release builds.</summary>
    public static float DevProductionSpeed = 1f;

    /// <summary>Training, construction and research speed: the dev multiplier times the match hypotheses.</summary>
    public static float ProductionSpeed => DevProductionSpeed * MatchModifiers.Production;

    private static bool loaded;
    private static Dictionary<UnitType, UnitDef> units;
    private static Dictionary<BuildingType, BuildingDef> buildings;
    private static TechDef[] technologies;
    private static HypothesisDef[] hypotheses;
    private static OperationDef[] operations;
    private static MacroDef[] macros;
    private static GameConstants constants;
    private static BotProfileSet botProfiles;

    public static GameConstants Constants { get { EnsureLoaded(); return constants; } }
    public static IReadOnlyList<TechDef> Technologies { get { EnsureLoaded(); return technologies; } }
    public static IReadOnlyList<HypothesisDef> Hypotheses { get { EnsureLoaded(); return hypotheses; } }
    public static IReadOnlyList<OperationDef> Operations { get { EnsureLoaded(); return operations; } }
    public static MacroDef GetMacro(string name) { EnsureLoaded(); return Array.Find(macros, m => m.name == name); }

    /// <summary>Solo bot difficulties and postures (ai/bot/bot_profiles.json); unit/building numbers stay in the knowledge files.</summary>
    public static BotProfileSet BotProfiles { get { EnsureLoaded(); return botProfiles; } }

    public static BotDifficulty GetBotDifficulty(string name)
    {
        foreach (var d in BotProfiles.difficulties)
            if (string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase)) return d;
        return null;
    }

    public static BotPosture GetBotPosture(string name)
    {
        foreach (var p in BotProfiles.postures)
            if (string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase)) return p;
        return null;
    }

    public static UnitDef GetUnit(UnitType type) { EnsureLoaded(); return units[type]; }
    public static BuildingDef GetBuilding(BuildingType type) { EnsureLoaded(); return buildings[type]; }

    /// <summary>Matches a technology by key, id, display name or alias (case/separator-insensitive). Null if unknown.</summary>
    public static TechDef FindTechnology(string idOrAlias)
    {
        EnsureLoaded();
        string wanted = Normalize(idOrAlias);
        if (wanted.Length == 0) return null;
        foreach (var t in technologies)
        {
            if (Normalize(t.key) == wanted || Normalize(t.id) == wanted || Normalize(t.name) == wanted) return t;
            if (t.aliases != null)
                foreach (var a in t.aliases)
                    if (Normalize(a) == wanted) return t;
        }
        return null;
    }

    public static OperationDef GetOperation(string name)
    {
        EnsureLoaded();
        foreach (var op in operations)
            if (string.Equals(op.name, name, StringComparison.OrdinalIgnoreCase)) return op;
        return null;
    }

    /// <summary>Value multiplier = valueBase + valueStep × clamp(Value, 0, 10).</summary>
    public static float ValueMultiplier(int value)
    {
        var c = Constants.combat;
        return c.valueBase + c.valueStep * Mathf.Clamp(value, 0, 10);
    }

    /// <summary>counterBonus if the attacker counters the defender, counterPenalty if the defender counters the attacker, else 1.</summary>
    public static float CounterMultiplier(UnitType attacker, UnitType defender)
    {
        if (Counters(attacker, defender.ToString())) return Constants.combat.counterBonus;
        if (Counters(defender, attacker.ToString())) return Constants.combat.counterPenalty;
        return 1f;
    }

    public static bool Counters(UnitType attacker, string targetName)
    {
        var list = GetUnit(attacker).counters;
        return list != null && Array.IndexOf(list, targetName) >= 0;
    }

    public static int CarryCapacityFor(ResourceType type)
    {
        var c = Constants.carryCapacity;
        return type switch
        {
            ResourceType.Food => c.food,
            ResourceType.Wood => c.wood,
            ResourceType.Gold => c.gold,
            _ => 0
        };
    }

    public static string FormatCost(ResourceCost cost)
    {
        var parts = new List<string>(3);
        if (cost.food > 0) parts.Add($"{cost.food}F");
        if (cost.wood > 0) parts.Add($"{cost.wood}W");
        if (cost.gold > 0) parts.Add($"{cost.gold}G");
        return parts.Count > 0 ? string.Join(" ", parts) : "Free";
    }

    public static string ReadRawJson(string fileName) => ReadRawJson(KnowledgeFolder, fileName);

    public static string ReadRawJson(string folder, string fileName)
    {
#if UNITY_EDITOR
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", folder, fileName + ".json"));
        if (!File.Exists(path)) throw new InvalidOperationException($"[GameData] Missing knowledge file: {path}");
        return File.ReadAllText(path);
#else
        var asset = Resources.Load<TextAsset>($"{ResourcesFolder}/{fileName}");
        if (asset == null) throw new InvalidOperationException($"[GameData] Missing Resources/{ResourcesFolder}/{fileName}.json in build");
        return asset.text;
#endif
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        loaded = false;
        DevProductionSpeed = 1f;
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;

        units = new Dictionary<UnitType, UnitDef>();
        foreach (var u in ParseArray<UnitDef>("units"))
            units[ParseEnum<UnitType>(u.name, "units")] = u;

        buildings = new Dictionary<BuildingType, BuildingDef>();
        foreach (var b in ParseArray<BuildingDef>("buildings"))
            buildings[ParseEnum<BuildingType>(b.name, "buildings")] = b;

        technologies = ParseArray<TechDef>("technologies");
        operations = Array.FindAll(ParseArray<OperationDef>("operations"), o => o.type != "macro");
        macros = Array.FindAll(ParseArray<MacroDef>("operations"), m => m.type == "macro");
        hypotheses = ParseArray<HypothesisDef>("hypotheses");
        constants = JsonUtility.FromJson<GameConstants>(ReadRawJson("game_constants"));
        botProfiles = LoadBotProfiles();

        foreach (UnitType t in Enum.GetValues(typeof(UnitType)))
            if (!units.ContainsKey(t)) throw new InvalidOperationException($"[GameData] units.json has no entry for {t}");
        foreach (BuildingType t in Enum.GetValues(typeof(BuildingType)))
            if (!buildings.ContainsKey(t)) throw new InvalidOperationException($"[GameData] buildings.json has no entry for {t}");

        var sources = new string[FileNames.Length + 1];
        for (int i = 0; i < FileNames.Length; i++) sources[i] = ReadRawJson(FileNames[i]);
        sources[FileNames.Length] = ReadRawJson(BotFolder, BotProfilesFile);
        contentFingerprint = HashContent(sources);
        loaded = true;
    }

    private static BotProfileSet LoadBotProfiles()
    {
        var set = JsonUtility.FromJson<BotProfileSet>(ReadRawJson(BotFolder, BotProfilesFile));
        foreach (var p in set.postures)
        {
            p.Builds = Array.ConvertAll(p.buildOrder, n => ParseEnum<BuildingType>(n, BotProfilesFile));
            p.Units = Array.ConvertAll(p.unitMix, n => ParseEnum<UnitType>(n, BotProfilesFile));
            if (p.gatherShare == null || p.gatherShare.Length != 3 || p.gatherShare[0] + p.gatherShare[1] + p.gatherShare[2] <= 0)
                throw new InvalidOperationException($"[GameData] {BotProfilesFile}.json: posture {p.name} needs gatherShare [food, wood, gold]");
        }
        foreach (var d in set.difficulties)
            foreach (var name in d.postures)
                if (Array.Find(set.postures, p => p.name == name) == null)
                    throw new InvalidOperationException($"[GameData] {BotProfilesFile}.json: unknown posture '{name}' in {d.name}");
        return set;
    }

    private static T[] ParseArray<T>(string fileName)
    {
        return JsonUtility.FromJson<ArrayWrapper<T>>("{\"items\":" + ReadRawJson(fileName) + "}").items;
    }

    private static T ParseEnum<T>(string name, string fileName) where T : struct
    {
        if (Enum.TryParse(name, out T value)) return value;
        throw new InvalidOperationException($"[GameData] {fileName}.json: unknown name '{name}'");
    }

    private static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var chars = new List<char>(s.Length);
        foreach (char ch in s)
            if (char.IsLetterOrDigit(ch)) chars.Add(char.ToLowerInvariant(ch));
        return new string(chars.ToArray());
    }
}

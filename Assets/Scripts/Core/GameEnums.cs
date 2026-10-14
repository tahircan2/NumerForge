using System;

public enum ResourceType
{
    Food,
    Wood,
    Gold,
    NumberEssence
}

public enum TerrainType
{
    Plain,
    Forest,
    GoldMine,
    Farmland,
    Water,
    RoughTerrain,
    Bridge
}

public enum UnitType
{
    Worker,
    Spearman,
    Archer,
    Cavalry,
    Siege,
    NumericAdept,
    Scout
}

public enum BuildingType
{
    TownCenter,
    Barracks,
    ArcheryRange,
    Stable,
    SiegeWorkshop,
    Observatory,
    Academy,
    House,
    GatheringCamp,
    Farm,
    Tower,
    Wall
}

public enum UnitState
{
    Idle,
    Moving,
    Gathering,
    Carrying,
    Attacking,
    Constructing
}

public enum FogState
{
    Unexplored,
    Explored,
    Visible
}

[Serializable]
public struct ResourceCost
{
    public int food;
    public int wood;
    public int gold;

    public ResourceCost(int f, int w, int g)
    {
        food = f;
        wood = w;
        gold = g;
    }
}

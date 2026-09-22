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
    NumericAdept
}

public enum BuildingType
{
    TownCenter,
    Barracks,
    ArcheryRange,
    Stable,
    SiegeWorkshop,
    Observatory,
    Academy
}

public enum UnitState
{
    Idle,
    Moving,
    Gathering,
    Carrying,
    Attacking
}

public enum CounterType
{
    None,
    Spear,
    Ranged,
    Cavalry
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

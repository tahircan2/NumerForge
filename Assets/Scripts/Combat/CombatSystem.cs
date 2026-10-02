using UnityEngine;

/// <summary>
/// Single damage formula (rules.md → Combat; coefficients in game_constants.json):
/// Damage = max(minDamage, round(baseDamage × counter × value × siege) − armor); against a unit, rules.md
/// "Formation Combat" (shield wall, charge, flank) also scales the multiplier and armor.
/// </summary>
public static class CombatSystem
{
    public static int ComputeDamage(Unit attacker, Unit defender)
    {
        var c = GameData.Constants.combat;
        bool flank = IsFlankHit(attacker, defender);
        bool wall = !flank && defender.IsShieldWall; // the shield faces front only
        float formation = 1f;
        if (attacker.IsRanged)
        {
            if (wall) formation *= c.shieldWallRangedMultiplier;
        }
        else
        {
            if (attacker.unitType == UnitType.Cavalry && attacker.chargeRun >= c.chargeMinDistance && !wall) formation *= c.chargeMultiplier;
            if (flank) formation *= c.flankMultiplier;
        }
        return ComputeDamage(attacker, GameData.CounterMultiplier(attacker.unitType, defender.unitType) * formation,
            defender.armor + (wall ? c.shieldWallArmorBonus : 0), isBuilding: false);
    }

    /// <summary>Town Center arrow from a fixed point: a shield wall facing it blocks like it does unit arrows.</summary>
    public static int ComputeArrowDamage(Vector3 from, int arrowDamage, Unit defender)
    {
        var c = GameData.Constants.combat;
        bool wall = !IsFlankHit(from, defender) && defender.IsShieldWall;
        float raw = arrowDamage * (wall ? c.shieldWallRangedMultiplier : 1f);
        return Mathf.Max(c.minDamage, Mathf.RoundToInt(raw - defender.armor - (wall ? c.shieldWallArmorBonus : 0)));
    }

    private static bool IsFlankHit(Unit attacker, Unit defender) => IsFlankHit(attacker.transform.position, defender);

    // From behind the defender's shoulder line; a unit faces where it walks or what it fights.
    private static bool IsFlankHit(Vector3 from, Unit defender)
    {
        Vector3 toAttacker = from - defender.transform.position;
        toAttacker.y = 0f;
        return Vector3.Dot(defender.transform.forward, toAttacker) < 0f;
    }

    public static int ComputeDamage(Unit attacker, Building target) =>
        ComputeDamage(attacker, 1f, target.armor, isBuilding: true);

    private static int ComputeDamage(Unit attacker, float counter, int armor, bool isBuilding)
    {
        float raw = attacker.attackDamage * counter * AttackerValueMultiplier(attacker);
        if (IsSiege(attacker))
            raw *= isBuilding ? GameData.Constants.combat.siegeVsBuildingMultiplier : GameData.Constants.combat.siegeVsUnitMultiplier;
        return Mathf.Max(GameData.Constants.combat.minDamage, Mathf.RoundToInt(raw - armor));
    }

    public static void ExecuteAttack(Unit attacker, Unit defender)
    {
        if (!IsAuthority || attacker == null || defender == null || defender.IsDead) return;
        if (!RollsHit(attacker)) return;

        int netDamage = ComputeDamage(attacker, defender);

        // Section 26: Direct combat reveals enemy unit value
        attacker.RevealValue(GameData.Constants.combat.combatRevealSeconds);
        defender.RevealValue(GameData.Constants.combat.combatRevealSeconds);

        defender.TakeDamage(netDamage, attacker);
        attacker.chargeRun = 0f; // a charge lands once
    }

    public static void ExecuteAttackOnBuilding(Unit attacker, Building target)
    {
        if (!IsAuthority || attacker == null || target == null || target.IsDestroyed) return;
        if (!RollsHit(attacker)) return;

        int netDamage = ComputeDamage(attacker, target);
        target.TakeDamage(netDamage);
    }

    // Plan 4.1: only the host (or an offline session) simulates combat; clients read HP from snapshots.
    public static bool IsAuthority => RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.IsHostAuthority;

    // rules.md: Rain gives ranged attacks in the Contested Center a miss chance.
    private static bool RollsHit(Unit attacker) =>
        WeatherManager.Instance == null || WeatherManager.Instance.RollRangedHit(attacker);

    // Section 27: Workers carry no Value; every military unit scales with it.
    private static float AttackerValueMultiplier(Unit attacker) =>
        attacker.unitType == UnitType.Worker ? 1f : GameData.ValueMultiplier(attacker.unitValue);

    private static bool IsSiege(Unit attacker) => GameData.Counters(attacker.unitType, "Buildings");
}

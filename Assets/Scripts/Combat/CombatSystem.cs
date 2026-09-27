using UnityEngine;

/// <summary>
/// Single damage formula (rules.md → Combat; coefficients in game_constants.json):
/// Damage = max(minDamage, round(baseDamage × counter × value × siege) − armor)
/// </summary>
public static class CombatSystem
{
    public static int ComputeDamage(Unit attacker, Unit defender) =>
        ComputeDamage(attacker, GameData.CounterMultiplier(attacker.unitType, defender.unitType), defender.armor, isBuilding: false);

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
        attacker.RevealValue();
        defender.RevealValue();

        defender.TakeDamage(netDamage, attacker);

        Debug.Log($"[Combat] ⚔️ {attacker.unitType} ({attacker.teamId}, V:{attacker.unitValue}) hit {defender.unitType} ({defender.teamId}) for {netDamage}. Target HP: {defender.currentHealth}/{defender.maxHealth}");
    }

    public static void ExecuteAttackOnBuilding(Unit attacker, Building target)
    {
        if (!IsAuthority || attacker == null || target == null || target.IsDestroyed) return;
        if (!RollsHit(attacker)) return;

        int netDamage = ComputeDamage(attacker, target);
        target.TakeDamage(netDamage);

        Debug.Log($"[Combat] ⚔️ {attacker.unitType} ({attacker.teamId}) hit {target.buildingType} ({target.teamId}) for {netDamage}. HP: {target.currentHealth}/{target.maxHealth}");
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

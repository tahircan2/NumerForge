using UnityEngine;

/// <summary>
/// Single damage formula (rules.md → Combat; coefficients in game_constants.json):
/// Damage = max(minDamage, round(baseDamage × counter × value × siege) − armor)
/// </summary>
public static class CombatSystem
{
    public static int ComputeDamage(Unit attacker, Unit defender)
    {
        float raw = attacker.attackDamage
                    * GameData.CounterMultiplier(attacker.unitType, defender.unitType)
                    * AttackerValueMultiplier(attacker);
        if (IsSiege(attacker)) raw *= GameData.Constants.combat.siegeVsUnitMultiplier;
        return Mitigate(raw, defender.armor);
    }

    public static int ComputeBuildingDamage(Unit attacker, Building target)
    {
        float raw = attacker.attackDamage * AttackerValueMultiplier(attacker);
        if (IsSiege(attacker)) raw *= GameData.Constants.combat.siegeVsBuildingMultiplier;
        return Mitigate(raw, target.armor);
    }

    public static void ExecuteAttack(Unit attacker, Unit defender)
    {
        if (attacker == null || defender == null || defender.IsDead) return;

        int netDamage = ComputeDamage(attacker, defender);

        // Section 26: Direct combat reveals enemy unit value
        attacker.isValueRevealed = true;
        defender.isValueRevealed = true;

        defender.TakeDamage(netDamage);

        // Forward damage to Host if we are a network Client
        if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            string defId = !string.IsNullOrEmpty(defender.unitId) ? defender.unitId : defender.name;
            NetworkedActionRequest.Instance.RequestDamageUnitAuthoritative(attacker.teamId, defId, netDamage);
        }

        Debug.Log($"[Combat] ⚔️ {attacker.unitType} ({attacker.teamId}, V:{attacker.unitValue}) hit {defender.unitType} ({defender.teamId}) for {netDamage}. Target HP: {defender.currentHealth}/{defender.maxHealth}");
    }

    public static void ExecuteAttackOnBuilding(Unit attacker, Building target)
    {
        if (attacker == null || target == null || target.IsDestroyed) return;

        int netDamage = ComputeBuildingDamage(attacker, target);
        target.TakeDamage(netDamage);

        // Forward damage to Host if we are a network Client
        if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            NetworkedActionRequest.Instance.RequestDamageBuildingAuthoritative(attacker.teamId, target.buildingId, netDamage);
        }

        Debug.Log($"[Combat] ⚔️ {attacker.unitType} ({attacker.teamId}) hit {target.buildingType} ({target.teamId}) for {netDamage}. HP: {target.currentHealth}/{target.maxHealth}");
    }

    // Section 27: Workers carry no Value; every military unit scales with it.
    private static float AttackerValueMultiplier(Unit attacker) =>
        attacker.unitType == UnitType.Worker ? 1f : GameData.ValueMultiplier(attacker.unitValue);

    private static bool IsSiege(Unit attacker) => GameData.Counters(attacker.unitType, "Buildings");

    private static int Mitigate(float raw, int armor) =>
        Mathf.Max(GameData.Constants.combat.minDamage, Mathf.RoundToInt(raw - armor));
}

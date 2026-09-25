using UnityEngine;

public static class CombatSystem
{
    public static float GetCounterMultiplier(CounterType attacker, CounterType defender)
    {
        if (attacker == CounterType.Spear && defender == CounterType.Cavalry) return 1.5f;
        if (attacker == CounterType.Cavalry && defender == CounterType.Ranged) return 1.5f;
        if (attacker == CounterType.Ranged && defender == CounterType.Spear) return 1.5f;

        if (defender == CounterType.Spear && attacker == CounterType.Cavalry) return 0.75f;
        if (defender == CounterType.Cavalry && attacker == CounterType.Ranged) return 0.75f;
        if (defender == CounterType.Ranged && attacker == CounterType.Spear) return 0.75f;

        return 1.0f;
    }

    /// <summary>
    /// Master Spec Section 27.2: Arithmetic Value Multiplier Formula
    /// ValueMultiplier(V) = 0.5 + 0.25 * V
    /// V in [0, 10]: V=0 -> 0.50x, V=2 -> 1.00x, V=3 -> 1.25x, V=4 -> 1.50x, V=10 -> 3.00x
    /// </summary>
    public static float GetValueMultiplier(int attackerValue)
    {
        int clampedVal = Mathf.Clamp(attackerValue, 0, 10);
        return 0.5f + (0.25f * clampedVal);
    }

    // Overload for compatibility
    public static float GetValueMultiplier(int attackerValue, int defenderValue)
    {
        return GetValueMultiplier(attackerValue);
    }

    public static void ExecuteAttack(Unit attacker, Unit defender)
    {
        if (attacker == null || defender == null || defender.IsDead) return;

        float counterMult = GetCounterMultiplier(attacker.counterType, defender.counterType);
        // Section 27: Workers have no Value; military units scale with Value
        float valueMult = (attacker.unitType == UnitType.Worker) ? 1.0f : GetValueMultiplier(attacker.unitValue);

        // Section 27.2 & 28: EffectiveDamage = Max(1, RoundToInt((BaseDamage * CounterMult * ValueMult) - Armor))
        float rawDamage = attacker.attackDamage * counterMult * valueMult;
        int netDamage = Mathf.Max(1, Mathf.RoundToInt(rawDamage - defender.armor));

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

        Debug.Log($"[Combat] ⚔️ {attacker.unitType} ({attacker.teamId}, V:{attacker.unitValue}) attacked {defender.unitType} ({defender.teamId}, V:{defender.unitValue}) for {netDamage} dmg (Counter: {counterMult:F2}x, ValueMult: {valueMult:F2}x, Target HP: {defender.currentHealth}/{defender.maxHealth})");
    }
}

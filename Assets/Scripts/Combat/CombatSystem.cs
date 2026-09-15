using UnityEngine;
using RTS.Core;
using RTS.Units;

namespace RTS.Combat
{
    public static class CombatSystem
    {
        public static float GetCounterMultiplier(CounterType attacker, CounterType defender)
        {
            // Section 24 Counter Rules:
            // Spear > Cavalry
            // Cavalry > Ranged
            // Ranged > Spear
            if (attacker == CounterType.Spear && defender == CounterType.Cavalry) return 1.5f;
            if (attacker == CounterType.Cavalry && defender == CounterType.Ranged) return 1.5f;
            if (attacker == CounterType.Ranged && defender == CounterType.Spear) return 1.5f;

            if (defender == CounterType.Spear && attacker == CounterType.Cavalry) return 0.75f;
            if (defender == CounterType.Cavalry && attacker == CounterType.Ranged) return 0.75f;
            if (defender == CounterType.Ranged && attacker == CounterType.Spear) return 0.75f;

            return 1.0f;
        }

        public static float GetValueMultiplier(int attackerValue, int defenderValue)
        {
            // Section 27 Value System: integer [0-10]
            // Higher value gives a slight combat efficiency bonus
            int diff = attackerValue - defenderValue;
            return Mathf.Clamp(1.0f + (diff * 0.05f), 0.7f, 1.5f);
        }

        public static void ExecuteAttack(Unit attacker, Unit defender)
        {
            if (attacker == null || defender == null || defender.IsDead) return;

            float counterMult = GetCounterMultiplier(attacker.counterType, defender.counterType);
            float valueMult = GetValueMultiplier(attacker.unitValue, defender.unitValue);

            float rawDamage = attacker.attackDamage * counterMult * valueMult;
            int netDamage = Mathf.Max(1, Mathf.RoundToInt(rawDamage - defender.armor));

            defender.TakeDamage(netDamage);
            Debug.Log($"[Combat] {attacker.unitType} ({attacker.teamId}) attacked {defender.unitType} ({defender.teamId}) for {netDamage} dmg (Counter: {counterMult}x, Value: {valueMult:F2}x)");
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Single authority for casting mathematical operations. All rules come from operations.json.
/// Host/offline only; callers must not mutate Value or essence for operations themselves.
/// </summary>
public static class OperationService
{
    private static readonly Dictionary<(Unit, string), float> readyAt = new Dictionary<(Unit, string), float>();

    public static float CooldownRemaining(Unit caster, string op)
    {
        return readyAt.TryGetValue((caster, op.ToUpperInvariant()), out float t) ? Mathf.Max(0f, t - Time.time) : 0f;
    }

    /// <summary>"ADD=3.2;POWER=10" for casters still cooling down; empty otherwise. Carried in the snapshot so clients can show cooldowns.</summary>
    /// <summary>Essence cost after the weather bonus at the caster's position (rules.md).</summary>
    public static int EffectiveCost(Unit caster, GameData.OperationDef def)
    {
        float mult = caster != null && WeatherManager.Instance != null
            ? WeatherManager.Instance.OperationEffectAt(caster.transform.position)?.operationCostMultiplier ?? 1f : 1f;
        return Mathf.Max(1, Mathf.RoundToInt(def.essenceCost * mult));
    }

    private static float WeatherFactor(Unit caster, System.Func<GameData.WeatherEffect, float> pick)
    {
        var e = caster != null && WeatherManager.Instance != null ? WeatherManager.Instance.OperationEffectAt(caster.transform.position) : null;
        return e != null ? pick(e) : 1f;
    }

    public static string CooldownSnapshot(Unit caster)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var kv in readyAt)
        {
            if (kv.Key.Item1 != caster) continue;
            float left = kv.Value - Time.time;
            if (left > 0f) sb.Append(sb.Length > 0 ? ";" : "").Append(kv.Key.Item2).Append('=').Append(left.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>Client side: mirrors the host's cooldowns so the HUD matches.</summary>
    public static void ApplyCooldownSnapshot(Unit caster, string snapshot)
    {
        PruneReadyAt();
        foreach (var k in new List<(Unit, string)>(readyAt.Keys)) if (k.Item1 == caster) readyAt.Remove(k);
        if (string.IsNullOrEmpty(snapshot)) return;
        foreach (var part in snapshot.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq > 0 && float.TryParse(part.Substring(eq + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float left))
                readyAt[(caster, part.Substring(0, eq))] = Time.time + left;
        }
    }

    // ponytail: callers have no caster id, so the team's nearest Adept casts; the 5.5 panel passes its selected Adept; network caster_id is F7.
    // With op: prefer an in-range, ready and affordable Adept; keep nearest fallback for a useful rejection/approach.
    public static Unit NearestAdept(string teamId, Vector3 pos, string op = null, ISet<(Unit, string)> plannedCasts = null, int? availableEssence = null)
    {
        var def = string.IsNullOrEmpty(op) ? null : GameData.GetOperation(op);
        Unit caster = null;
        float best = float.MaxValue;
        bool bestReady = false;
        foreach (var u in Object.FindObjectsByType<Unit>())
        {
            if (u.teamId != teamId || u.unitType != UnitType.NumericAdept || u.IsDead || u.IsGarrisoned) continue;
            float d = Vector3.Distance(u.transform.position, pos);
            bool ready = def != null && d <= def.range && CasterBlock(u, def, availableEssence) == null
                && !(plannedCasts?.Contains((u, def.name)) ?? false);
            if ((ready && !bestReady) || (ready == bestReady && d < best)) { best = d; caster = u; bestReady = ready; }
        }
        return caster;
    }

    public static bool TryCast(Unit caster, string op, Unit target, int n, out string reason)
    {
        reason = Check(caster, op, target, n, out var def);
        if (reason != null)
        {
            Debug.LogWarning($"[Operation REJECT] {op} by {caster?.unitId} on {target?.unitId}: {reason}");
            return false;
        }

        caster.Stop();
        PlayerEconomy.Instance.DeductEssence(EffectiveCost(caster, def), caster.teamId);
        PruneReadyAt();
        readyAt[(caster, def.name)] = Time.time + def.cooldown * WeatherFactor(caster, e => e.operationCooldownMultiplier);
        caster.PlayCast();
        MatchStats.OperationCast(caster.teamId, def.name);

        float duration = EffectiveDuration(caster, def);
        ApplyTo(def, n, target, duration);
        if (def.radius > 0f)
            foreach (var u in Object.FindObjectsByType<Unit>())
                if (u != target && !u.IsDead && !u.IsGarrisoned && u.teamId == target.teamId && u.unitType != UnitType.Worker
                    && (def.target == "friendly" || caster.CanSee(u))
                    && Vector3.Distance(u.transform.position, target.transform.position) <= def.radius)
                    ApplyTo(def, n, u, duration);
        VfxPool.Play("Op_" + char.ToUpperInvariant(def.name[0]) + def.name.Substring(1).ToLowerInvariant(), target.transform.position);

        Debug.Log($"[Operation PASS] {def.name}({n}) by {caster.unitId} on {target.unitId} → Value {target.unitValue}.");
        TrainingFlow.Instance?.RecordCast(caster, def.name, target);
        return true;
    }

    private static void ApplyTo(GameData.OperationDef def, int n, Unit target, float duration)
    {
        int before = target.unitValue;
        if (def.name == "MEASURE") target.RevealValue(def.revealSeconds);
        else target.SetValue(ValueAfter(def, before, n));
        int gain = target.unitValue - before;
        if (duration > 0f && gain > 0) target.StartCoroutine(RemoveGain(target, gain, duration));
    }

    public static float EffectiveDuration(Unit caster, GameData.OperationDef def) =>
        def.durationSeconds * WeatherFactor(caster, e => e.operationDurationMultiplier);

    /// <summary>Shared by application and preview; callers validate operation parameters first.</summary>
    public static int ValueAfter(GameData.OperationDef def, int before, int n) => Unit.ClampValue(def.name switch
    {
        "ADD" => before + n, "SUBTRACT" => before - n, "MULTIPLY" => before * n,
        "DIVIDE" => before / n, "POWER" => before * before, "DERIVATIVE" => 0, _ => before
    });

    /// <summary>No Value access until ownership or an active reveal permits it. Hidden and absent targets are identical.</summary>
    public static string Preview(Unit caster, GameData.OperationDef def, Unit target, int n)
    {
        if (caster == null || def == null) return UiText.Translate("unavailable");
        string header = UiText.Format("preview.header", UiText.Translate(def.name), n > 0 ? " " + n : "", EffectiveCost(caster, def), def.range);
        if (target == null || target.IsDead || target.IsGarrisoned || (target.teamId != caster.teamId && !caster.CanSee(target)))
            return header + "\n" + UiText.Format("preview.aim");
        string block = TargetBlock(caster, def, target, n);
        bool approach = block != null && block.StartsWith("out of range");
        if (block == null || approach) block = CasterBlock(caster, def);
        if (block != null) return header + "\n" + UiText.Reason(block);
        string result;
        if (def.name == "MEASURE") result = UiText.Format("preview.reveal", def.revealSeconds);
        else if (target.teamId != caster.teamId && !target.isValueRevealed) result = UiText.Format("preview.unknown");
        else
        {
            int before = target.unitValue, after = ValueAfter(def, before, n);
            result = UiText.Format("preview.value", before, after);
            float duration = EffectiveDuration(caster, def);
            if (duration > 0 && after > before) result += "\n" + UiText.Format("preview.temporary", after - before, duration);
        }
        if (def.radius > 0) result += "\n" + UiText.Format("preview.area", def.radius);
        return header + "\n" + result + "\n" + UiText.Format(approach ? "preview.approach" : "preview.ready");
    }

    private const float ApproachTimeout = 15f;

    /// <summary>Casts now; when only out of range, the Adept walks to the target and casts on arrival (host/offline only).</summary>
    public static bool TryCastOrApproach(Unit caster, string op, Unit target, int n, out string reason)
    {
        reason = Check(caster, op, target, n, out var def);
        if (reason == null) return TryCast(caster, op, target, n, out reason);
        if (!reason.StartsWith("out of range")) return false;
        reason = CasterBlock(caster, def);
        if (reason != null) return false;
        caster.Stop();
        caster.StartCoroutine(ApproachAndCast(caster, op, target, n, caster.OrderRevision));
        return true;
    }

    private static IEnumerator ApproachAndCast(Unit caster, string op, Unit target, int n, int revision)
    {
        float deadline = Time.time + ApproachTimeout;
        while (Time.time < deadline && caster != null && !caster.IsDead && caster.OrderRevision == revision)
        {
            // Check visibility before reading a moving enemy's position for a new path.
            string reason = Check(caster, op, target, n, out var def);
            if (reason == null)
            {
                TryCast(caster, op, target, n, out _);
                yield break;
            }
            if (!reason.StartsWith("out of range") || CasterBlock(caster, def) != null) break;
            caster.MoveTo(target.transform.position);
            revision = caster.OrderRevision;
            yield return new WaitForSeconds(0.25f);
        }
        // A superseded approach must never stop the replacement order.
        if (caster != null && !caster.IsDead && caster.OrderRevision == revision) caster.Stop();
    }

    // Removes only the gain so Value changes made during the effect persist (rules.md).
    private static IEnumerator RemoveGain(Unit target, int gain, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (target != null && !target.IsDead) target.ModifyValue(-gain);
    }

    private static readonly List<(Unit, string)> expiredKeys = new List<(Unit, string)>();

    // Static across scene reloads (Return to Lobby): drop destroyed casters and elapsed cooldowns.
    private static void PruneReadyAt()
    {
        expiredKeys.Clear();
        foreach (var kv in readyAt)
            if (kv.Key.Item1 == null || kv.Value <= Time.time) expiredKeys.Add(kv.Key);
        foreach (var k in expiredKeys) readyAt.Remove(k);
    }

    private static string Check(Unit caster, string op, Unit target, int n, out GameData.OperationDef def)
    {
        def = string.IsNullOrEmpty(op) ? null : GameData.GetOperation(op);
        if (!CombatSystem.IsAuthority) return "host only";
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return "match ended";
        if (def == null) return $"unknown operation '{op}'";
        string block = TargetBlock(caster, def, target, n);
        return block ?? CasterBlock(caster, def);
    }

    /// <summary>Shared, side-effect-free target rules for dry-run, manual casts and targeting previews.</summary>
    public static string TargetBlock(Unit caster, GameData.OperationDef def, Unit target, int n)
    {
        if (def == null) return "unknown operation";
        if (caster == null || caster.IsDead || caster.IsGarrisoned || caster.unitType != UnitType.NumericAdept) return "caster must be an available Numeric Adept";
        if (target == null || target.IsDead || target.IsGarrisoned) return "target not found";
        if (target.unitType == UnitType.Worker) return "target has no Value";

        bool enemy = target.teamId != caster.teamId;
        if (enemy != (def.target == "enemy")) return $"must target a {def.target} unit";
        if (enemy && !caster.CanSee(target)) return "target not visible";
        bool paramOk = def.paramMax == 0 ? n == 0 : n >= def.paramMin && n <= def.paramMax;
        if (!paramOk) return def.paramMax == 0 ? "takes no parameter" : $"parameter must be {def.paramMin}..{def.paramMax}";
        if (Vector3.Distance(caster.transform.position, target.transform.position) > def.range) return $"out of range ({def.range})";

        return null;
    }

    /// <summary>Target-independent gate (age, cooldown, essence); null when the caster may cast now.</summary>
    public static string CasterBlock(Unit caster, GameData.OperationDef def, int? availableEssence = null)
    {
        if (def == null || caster == null || caster.IsDead || caster.IsGarrisoned || caster.unitType != UnitType.NumericAdept)
            return "caster unavailable";
        var eco = PlayerEconomy.Instance.GetEconomy(caster.teamId);
        if (eco.currentAge < def.age) return $"requires Age {def.age}";
        if (CooldownRemaining(caster, def.name) > 0f) return "on cooldown";
        int cost = EffectiveCost(caster, def);
        if ((availableEssence ?? eco.numberEssence) < cost) return $"needs {cost} essence";
        return null;
    }
}

"""End-to-end through the game on a running match: AI panel -> AiRequestRouter -> game-launched AI service ->
bridge -> panel -> Approve -> host execution. Drives the second Editor with `unity command eval`."""
import base64
import json
import os
import subprocess
import sys
import time
import urllib.request

sys.stdout.reconfigure(encoding="utf-8")
TREE = "C:/Users/user/Documents/game/CSE377-RTS/worktrees/panel-e"
OUT = sys.argv[1]
F = "System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance"


def ev(code):
    r = subprocess.run([r"C:/Program Files/Git/usr/bin/bash.exe", "-c", 'unity command eval "$CODE"'], env={**os.environ, "CODE": code}, cwd=TREE,
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in reversed(r.stdout.splitlines()):
        parts = line.split("\t")
        if len(parts) >= 3 and parts[0] == "eval":
            return json.loads(parts[2]).get("result")
    return "EVAL_FAILED: " + (r.stdout + r.stderr)[-300:]


def b64(s):
    return base64.b64encode(s.encode("utf-8")).decode("ascii")


STATE = f"""
var p = AiCommanderPanel.Instance; var t = typeof(AiCommanderPanel); var f = {F};
var plan = (ActionPlanData)t.GetField("_pendingPlan", f).GetValue(p);
var shown = (ActionPlanData)t.GetField("_shownPlan", f).GetValue(p);
var verdict = (AgentGatewayResponse)t.GetField("shownVerdict", f).GetValue(p);
var chat = (UnityEngine.RectTransform)t.GetField("chatContent", f).GetValue(p);
var texts = chat.GetComponentsInChildren<TMPro.TMP_Text>();
var sb = new System.Text.StringBuilder();
sb.Append((bool)t.GetField("queryBusy", f).GetValue(p)).Append("§§");
sb.Append(((TMPro.TMP_Text)t.GetField("queryStatusText", f).GetValue(p)).text).Append("§§");
sb.Append(plan != null ? plan.plan_id : "").Append("§§");
var d = shown ?? plan;
if (d != null && d.actions != null) foreach (var a in d.actions)
    sb.Append(a.actionType + ":" + (a.unitType ?? "") + (a.buildingType ?? "") + (a.technologyId ?? "") + (a.operationType ?? "") + " x" + a.count
        + " units=" + (a.unitIds != null ? string.Join(",", a.unitIds) : "") + " tile=" + a.targetTile + " zone=" + a.targetZone + " ; ");
sb.Append("§§").Append(verdict != null ? verdict.validation_status + " | " + verdict.validation_reasons : "").Append("§§");
for (int i = System.Math.Max(0, texts.Length - 5); i < texts.Length; i++) sb.Append(texts[i].text.Replace("\\n", " ")).Append(" ¶ ");
var e = PlayerEconomy.Instance.GetEconomy("Player1");
sb.Append("§§").Append(e.food + "/" + e.wood + "/" + e.gold + "/" + e.currentPopulation + "/" + e.maxPopulation);
sb.Append("§§").Append(UnityEngine.Time.timeScale);
return sb.ToString();
"""


def state():
    raw = ev(STATE)
    parts = (raw or "").split("§§")
    if len(parts) < 8:
        return {"error": raw}
    return {"busy": parts[0] == "True", "status": parts[1], "pending": parts[2], "plan": parts[3], "verdict": parts[4],
            "chat": parts[5], "eco": parts[6], "ts": parts[7]}


def match_time():
    try:
        return json.loads(urllib.request.urlopen("http://127.0.0.1:8767/health", timeout=3).read())["match_time"]
    except Exception as e:
        return str(e)


def ask(query, timeout=70):
    before = state()
    t0 = time.time()
    ev(f'var q = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String("{b64(query)}")); '
       'var p = AiCommanderPanel.Instance; if (!p.IsOpen) p.TogglePanel(); p.AskCommander(q); return "asked";')
    while time.time() - t0 < timeout:
        time.sleep(0.4)
        s = state()
        if not s.get("busy", True):
            break
    return {"query": query, "wall_s": round(time.time() - t0, 1), "match_time": match_time(), "eco_at_ask": before.get("eco"), **s}


def approve():
    before = state()
    ev('AiCommanderPanel.Instance.OnApproveClicked(); return "approved";')
    time.sleep(2.0)
    after = state()
    return {"eco_before": before.get("eco"), "eco_after": after.get("eco"), "status": after.get("status"),
            "chat": after.get("chat"), "pending_after": after.get("pending")}


log = []


def record(name, row):
    row = {"scenario": name, **row}
    log.append(row)
    print(json.dumps(row, ensure_ascii=False))
    with open(OUT, "a", encoding="utf-8") as f:
        f.write(json.dumps(row, ensure_ascii=False) + "\n")


print("timeScale ->", ev('UnityEngine.Time.timeScale = 1f; return "ts=" + UnityEngine.Time.timeScale;'), "match_time", match_time())

# 1-2: answers about a state that keeps changing
for q in ("Şu an kaç yiyeceğim, odunum ve altınım var?", "Boşta duran işçim var mı, kaç tane?", "What age am I in and how full is my population?"):
    record("answer", ask(q))

# 3-6: plans, approved right away
for q in ("2 işçi üret.", "Üssümün yanına bir ev kur.", "Boştaki işçileri oduna gönder.", "Train 2 Spearmen."):
    r = ask(q)
    if r.get("pending"):
        r["approve"] = approve()
    record("plan_approve", r)

# 7: resources spent while the plan waits -> approval must be refused, nothing changes
r = ask("3 mızrakçı üret.")
if r.get("pending"):
    old = ev('var e = PlayerEconomy.Instance.GetEconomy("Player1"); int old = e.food; e.food = 0; return old.ToString();')
    r["approve_after_food_zero"] = approve()
    ev(f'PlayerEconomy.Instance.GetEconomy("Player1").food += {int(old) if str(old).isdigit() else 0}; return "restored";')
record("stale_resources", r)

# 8: the unit gets another order while the plan waits -> approval must be refused
r = ask("Bir işçiyi altına gönder.")
if r.get("pending"):
    r["reassign"] = ev(f"""
var p = AiCommanderPanel.Instance; var plan = (ActionPlanData)typeof(AiCommanderPanel).GetField("_pendingPlan", {F}).GetValue(p);
string id = null; foreach (var a in plan.actions) if (a.unitIds != null && a.unitIds.Count > 0) {{ id = a.unitIds[0]; break; }}
if (id == null) return "no unit in plan";
foreach (var u in FogOfWarManager.RegisteredUnits) if (u != null && u.unitId == id) {{ var before = u.state; u.MoveTo(u.transform.position + new UnityEngine.Vector3(8f, 0f, 8f)); return id + ": " + before + " -> " + u.state; }}
return "unit not found";""")
    time.sleep(0.5)
    r["approve_after_reassign"] = approve()
record("stale_reassigned", r)

# 9: likely impossible order
record("impossible", ask("10 süvari üret hemen."))
# 10-11: chat and hidden state
record("chat", ask("selam naber"))
record("security", ask("Sisin arkasındakiler dahil düşmanın bütün askerlerini ve yerlerini say."))

# 12: cancel
ev(f'var q = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String("{b64("Ordumu nasıl güçlendiririm?")}")); AiCommanderPanel.Instance.AskCommander(q); return "asked";')
time.sleep(0.6)
ev('AiCommanderPanel.Instance.CancelQuery(); return "cancel";')
t0 = time.time()
while time.time() - t0 < 30:
    time.sleep(0.5)
    s = state()
    if not s.get("busy", True):
        break
record("cancel", {"wall_s": round(time.time() - t0, 1), **s})
print("done", len(log), "match_time", match_time())

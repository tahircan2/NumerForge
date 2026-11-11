"""Flowing match, one chat, through the game: answers, approvals, two stale approvals, cancel, order after cancel."""
import pathlib
import sys
import time

HERE = pathlib.Path(__file__).parent
src = (HERE / "live_drive.py").read_text(encoding="utf-8")
exec(src[:src.index('print("timeScale ->"')])  # helpers only

print(ev('''
int off = 0; foreach (var b in UnityEngine.Object.FindObjectsByType<SoloBotController>(UnityEngine.FindObjectsSortMode.None))
    if (b.Team == "Player1") { b.enabled = false; b.StopAllCoroutines(); off++; }
var e = PlayerEconomy.Instance.GetEconomy("Player1"); e.food += 600; e.wood += 500; e.gold += 400;
UnityEngine.Time.timeScale = 1f;
return "p1 bot off=" + off + " eco " + e.food + "/" + e.wood + "/" + e.gold + "/" + e.currentPopulation + "/" + e.maxPopulation;'''))


def reassign():
    return ev(f"""
var p = AiCommanderPanel.Instance; var plan = (ActionPlanData)typeof(AiCommanderPanel).GetField("_pendingPlan", {F}).GetValue(p);
string id = null; foreach (var a in plan.actions) if (a.unitIds != null && a.unitIds.Count > 0) {{ id = a.unitIds[0]; break; }}
if (id == null) return "no unit in plan";
foreach (var u in FogOfWarManager.RegisteredUnits) if (u != null && u.unitId == id) {{ var before = u.state; u.MoveTo(u.transform.position + new UnityEngine.Vector3(8f, 0f, 8f)); return id + ": " + before + " -> " + u.state; }}
return "unit not found";""")


def plan(q, name="plan_approve"):
    r = ask(q)
    if r.get("pending"):
        r["approve"] = approve()
    record(name, r)


record("answer", ask("Şu an kaç yiyeceğim, odunum ve altınım var?"))
plan("Üssümün yanına bir ev kur.")
plan("Boştaki işçileri oduna gönder.")

r = ask("Bir işçiyi altına gönder.")
if r.get("pending"):
    r["reassign"] = reassign()
    time.sleep(0.5)
    r["approve_after_reassign"] = approve()
record("stale_reassigned", r)

r = ask("3 mızrakçı üret.")
if r.get("pending"):
    old = ev('var e = PlayerEconomy.Instance.GetEconomy("Player1"); int old = e.food; e.food = 0; return old.ToString();')
    r["approve_after_food_zero"] = approve()
    ev(f'PlayerEconomy.Instance.GetEconomy("Player1").food += {int(old) if str(old).isdigit() else 0}; return "restored";')
record("stale_resources", r)

plan("Train 2 Spearmen.")
record("answer", ask("Boşta duran işçim var mı, kaç tane?"))

# spend down, ask, cancel; then refill and order: the order must be planned from the refilled state
print(ev('var e = PlayerEconomy.Instance.GetEconomy("Player1"); e.food = 70; return "food " + e.food;'))
ev(f'var q = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String("{b64("Ordumu nasıl güçlendiririm?")}")); AiCommanderPanel.Instance.AskCommander(q); return "asked";')
time.sleep(1.5)
ev('AiCommanderPanel.Instance.CancelQuery(); return "cancel";')
t0 = time.time()
while time.time() - t0 < 30:
    time.sleep(0.5)
    s = state()
    if not s.get("busy", True):
        break
record("cancel", {"wall_s": round(time.time() - t0, 1), **s})
print(ev('var e = PlayerEconomy.Instance.GetEconomy("Player1"); e.food = 930; return "food " + e.food;'))
plan("2 işçi üret.", "order_after_cancel")
record("answer", ask("Şu an nüfusum kaç ve kaç yiyeceğim var?"))
record("impossible", ask("10 süvari üret hemen."))
print("done", len(log), "match_time", match_time())

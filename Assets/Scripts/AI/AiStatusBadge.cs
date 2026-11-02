using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// HUD line beside the AI tab: gateway readiness from <c>/health</c>, model and the last reply's latency (A3-02).
/// It sits on the always-active HUD canvas, so it also runs the panel's requests: hiding the panel never drops a reply.
/// A client has no AI service of its own (A4): it shows the host's model and latency from its replies, never polls.
/// </summary>
public class AiStatusBadge : MonoBehaviour
{
    private const float PollSeconds = 10f;
    private static readonly Color Down = new Color(1f, 0.6f, 0.55f);

    private TMP_Text label;
    private string healthUrl;
    private string model;
    private float lastLatencyMs = -1f;
    private float nextPoll;
    private bool polling;
    private int shownLanguage = -1;
    private bool readyText;
    private string failureReason;

    private static bool ViaHost => RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority;

    public void Initialize(TMP_Text text, string queryUrl)
    {
        label = text;
        healthUrl = new Uri(new Uri(queryUrl), "/health").ToString();
    }

    // Polled only while the panel is closed; an open panel shows the request state itself.
    private void Update()
    {
        if (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.HasUnread)
        {
            Show(GameSettings.Language == 0 ? "AI: yeni mesaj" : "AI: new message", UiTheme.GoldText);
            return;
        }
        if (shownLanguage != GameSettings.Language)
        {
            shownLanguage = GameSettings.Language;
            if (readyText) ShowReady();
            else if (failureReason != null) Show(UiText.Format("ai.badge.off",UiText.Translate(failureReason)),Down);
        }
        if (ViaHost)
        {
            if (model == null && label != null && label.text != ViaHostText) Show(ViaHostText, UiTheme.Muted);
            return;
        }
        // The service host (A5) already polls /health; while it is not ready its line says why (starting, crashed, no key).
        var host = AiServiceHost.Instance;
        if (host != null && !host.IsReady)
        {
            Show(host.StatusText, host.Current == AiServiceHost.State.Starting ? UiTheme.Muted : Down);
            return;
        }
        if (polling || healthUrl == null || Time.unscaledTime < nextPoll) return;
        if (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen) return;
        Refresh();
    }

    private const string ViaHostText = "AI: host üzerinden";

    public void Refresh()
    {
        if (ViaHost) return;
        if (!polling && healthUrl != null && isActiveAndEnabled) StartCoroutine(Poll());
    }

    public void ReportReply(string replyModel, float latencyMs)
    {
        if (!string.IsNullOrEmpty(replyModel)) model = replyModel;
        lastLatencyMs = latencyMs;
        ShowReady();
    }

    private IEnumerator Poll()
    {
        polling = true;
        nextPoll = Time.unscaledTime + PollSeconds;
        using (var req = UnityWebRequest.Get(healthUrl))
        {
            req.timeout = 3;
            yield return req.SendWebRequest();
            polling = false;
            GatewayHealth health = req.result == UnityWebRequest.Result.Success ? Parse(req.downloadHandler.text) : null;
            if (health == null) { failureReason=null; Show("AI kapalı", Down); }
            else if (!health.ready) { failureReason=ReasonLabel(health.reason); Show(UiText.Format("ai.badge.off",UiText.Translate(failureReason)), Down); }
            else
            {
                if (!string.IsNullOrEmpty(health.model)) model = health.model;
                ShowReady();
            }
        }
    }

    private static GatewayHealth Parse(string json)
    {
        try { return JsonUtility.FromJson<GatewayHealth>(json); }
        catch (Exception) { return null; }
    }

    private static string ReasonLabel(string reason) =>
        reason == "no_api_key" ? "API anahtarı yok" : reason == "agent_unavailable" ? "ajan yüklenemedi" : reason;

    private void ShowReady()
    {
        Show(lastLatencyMs<0f ? UiText.Format("ai.service.ready",model) : UiText.Format("ai.badge.ready.time",model,lastLatencyMs/1000f),UiTheme.Muted);
        readyText=true;
        failureReason=null;
    }

    private void Show(string text, Color color)
    {
        readyText=false;
        if (label == null) return;
        label.text = text;
        label.color = color;
    }

    [Serializable]
    private class GatewayHealth
    {
        public bool ready;
        public string reason;
        public string model;
    }
}

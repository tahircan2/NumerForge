using UnityEngine;
using UnityEngine.UI;
using System.Linq;

/// <summary>
/// Overhead billboard health bar and Arithmetic Value badge for units and buildings.
/// Master Spec Section 26, 27, 28:
/// - Military units show a 3D World-Space Value badge: [V: 2], [V: 4], etc. — only for a few seconds after the Value (or
///   its reveal) changes and while the player aims an operation; the HUD carries own Values the rest of the time (P01).
/// - Workers and Buildings have no Value badge.
/// - Enemy unit Value is hidden ([V: ?]) until revealed by MEASURE operation or direct combat.
/// - Billboarded to main camera.
/// </summary>
public class WorldHealthBar : MonoBehaviour
{
    private static Material badgeMaterial;
    private static Material BadgeMaterial
    {
        get
        {
            if (badgeMaterial != null) return badgeMaterial;
            badgeMaterial = new Material(UiTheme.Body.material) { name = "UI_Font_Body Badge" };
            badgeMaterial.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0.2f);
            badgeMaterial.SetColor(TMPro.ShaderUtilities.ID_OutlineColor, new Color(0.08f, 0.05f, 0.02f));
            badgeMaterial.EnableKeyword("UNDERLAY_ON");
            badgeMaterial.SetColor(TMPro.ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.6f));
            badgeMaterial.SetFloat(TMPro.ShaderUtilities.ID_UnderlayOffsetY, -0.4f);
            badgeMaterial.SetFloat(TMPro.ShaderUtilities.ID_UnderlaySoftness, 0.3f);
            return badgeMaterial;
        }
    }

    private Unit targetUnit;
    private Building targetBuilding;
    private Transform camTransform;

    private GameObject canvasObj;
    private Slider healthSlider;
    private Image fillImage;
    private RectTransform fillRect;
    private CanvasGroup healthCanvasGroup;

    // Value Badge UI components
    private GameObject valueBadgeObj;
    private TMPro.TextMeshProUGUI valueText;
    private Image valueBadgeBg;
    private TMPro.TMP_Text teamText;

    private float lastHealth;
    private int shownValue = int.MinValue, lastUnitValue = int.MinValue;
    private int shownLanguage = -1;
    private float showTimer = 0f;
    private float valueTimer = 0f;
    private const float ValueShowSeconds = 3f;
    private bool isSelected = false;

    public void Initialize(Unit unit)
    {
        targetUnit = unit;
        lastHealth = unit.currentHealth;
        SetupCanvas(unit.transform, 2.65f);
    }

    public void Initialize(Building building)
    {
        targetBuilding = building;
        lastHealth = building.currentHealth;
        SetupCanvas(building.transform, 3.6f);
    }

    // Above the head (a rider's too) whatever the model's size; long weapons and fog-disabled renderers do not count.
    // Units without a humanoid rig (siege) use their renderer bounds.
    private static float TopOf(Transform t, float fallback)
    {
        float top = float.MinValue;
        foreach (var a in t.GetComponentsInChildren<Animator>(true))
            if (a.isHuman && a.GetBoneTransform(HumanBodyBones.Head) is Transform head) top = Mathf.Max(top, head.position.y + 0.55f * a.transform.lossyScale.y);
        if (top > float.MinValue)   // helmets and plumes: the skinned body reaches higher than the head bone suggests
            foreach (var r in t.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.enabled) top = Mathf.Max(top, r.bounds.max.y + 0.15f);
        if (top == float.MinValue)
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && !(r is LineRenderer)) top = Mathf.Max(top, r.bounds.max.y);
        return top > float.MinValue ? (top - t.position.y) / Mathf.Max(0.01f, t.lossyScale.y) : fallback;
    }

    private void SetupCanvas(Transform parent, float heightOffset)
    {
        if (Camera.main != null) camTransform = Camera.main.transform;

        canvasObj = new GameObject("Overhead_HealthBar");
        canvasObj.transform.SetParent(parent, false);
        canvasObj.transform.localPosition = new Vector3(0, heightOffset, 0);
        canvasObj.transform.localScale = Vector3.one * 0.012f; // Scaled for world space

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRT = canvasObj.GetComponent<RectTransform>();
        canvasRT.sizeDelta = new Vector2(120, 36);

        // 1. Health Bar Container & CanvasGroup (Auto-fades when full health, shows on damage or selection)
        GameObject healthContainer = new GameObject("HealthBar_Container");
        healthContainer.transform.SetParent(canvasObj.transform, false);
        RectTransform hcRT = healthContainer.AddComponent<RectTransform>();
        hcRT.anchoredPosition = new Vector2(0, -4);
        hcRT.sizeDelta = new Vector2(104, 12);

        healthCanvasGroup = healthContainer.AddComponent<CanvasGroup>();
        healthCanvasGroup.alpha = 0f;
        teamText = UiTheme.Text(healthContainer, "TeamNumber", Vector2.zero, new Vector2(0,1),
            new Vector2(-28,-4),new Vector2(-2,4),12f,UiTheme.Ivory,"",TMPro.TextAlignmentOptions.Center);
        teamText.enableAutoSizing = false;
        teamText.fontSize = 12f;
        teamText.fontSharedMaterial = BadgeMaterial;

        // Background bar (Dark border)
        GameObject bgObj = new GameObject("Bar_BG");
        bgObj.transform.SetParent(healthContainer.transform, false);
        RectTransform bgRT = bgObj.AddComponent<RectTransform>();
        bgRT.sizeDelta = new Vector2(104, 12);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.05f, 0.05f, 0.08f, 0.95f);
        bgImg.raycastTarget = false;
        Outline bgOut = bgObj.AddComponent<Outline>();
        bgOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
        bgOut.effectDistance = new Vector2(1f, -1f);

        // Fill area
        GameObject fillAreaObj = new GameObject("FillArea");
        fillAreaObj.transform.SetParent(bgObj.transform, false);
        RectTransform fillAreaRT = fillAreaObj.AddComponent<RectTransform>();
        fillAreaRT.anchorMin = Vector2.zero;
        fillAreaRT.anchorMax = Vector2.one;
        fillAreaRT.sizeDelta = Vector2.zero;

        // Fill image
        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(fillAreaObj.transform, false);
        RectTransform fillRT = fillObj.AddComponent<RectTransform>();
        fillRT.anchorMin = Vector2.zero;
        fillRT.anchorMax = Vector2.one;
        fillRT.sizeDelta = Vector2.zero;
        fillImage = fillObj.AddComponent<Image>();
        fillRect = fillRT; // sprite-less Image ignores Filled mode, so the bar width is the anchor
        fillImage.color = new Color(0.2f, 0.85f, 0.3f); // Healthy green
        fillImage.raycastTarget = false;

        // 2. Value Badge (Master Spec Section 26 & 27: Distinct badge for military units)
        valueBadgeObj = new GameObject("ValueBadge");
        valueBadgeObj.transform.SetParent(canvasObj.transform, false);
        RectTransform badgeRT = valueBadgeObj.AddComponent<RectTransform>();
        badgeRT.anchoredPosition = new Vector2(0, 11);
        badgeRT.sizeDelta = new Vector2(116, 16);

        valueBadgeBg = UiTheme.Sliced(valueBadgeObj, "NF_Card", new Color(0.035f, 0.05f, 0.082f, 0.94f), false);
        UiTheme.Sliced(UiTheme.Rect(valueBadgeObj, "Frame", Vector2.zero, Vector2.one).gameObject, "NF_CardFrame", UiTheme.Gold, false);

        valueText = UiTheme.Text(valueBadgeObj, "ValueText", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 12f,
            new Color(1f, 0.88f, 0.25f), ValueLabel(targetUnit != null ? targetUnit.teamId : targetBuilding.teamId, null), TMPro.TextAlignmentOptions.Center);
        valueText.fontStyle = TMPro.FontStyles.Bold;
        // World-space badge is below the screen-text floor and drawn over terrain: outline + underlay on one shared material.
        valueText.enableAutoSizing = false;
        valueText.overflowMode = TMPro.TextOverflowModes.Overflow;
        valueText.fontSize = 12f;
        valueText.fontSharedMaterial = BadgeMaterial;

        // Only military units possess an Arithmetic Value badge
        bool isMilitary = (targetUnit != null && !(targetUnit is WorkerUnit));
        valueBadgeObj.SetActive(isMilitary);
    }

    private bool placed;

    private void LateUpdate()
    {
        // The model is attached after Initialize: the bar takes its height from the head once the rig exists.
        if (!placed && targetUnit != null && canvasObj != null)
        {
            float h = TopOf(targetUnit.transform, -1f);
            if (h > 0f) { canvasObj.transform.localPosition = new Vector3(0f, h, 0f); placed = true; }
        }
        if (camTransform == null && Camera.main != null)
        {
            camTransform = Camera.main.transform;
        }

        if (camTransform != null && canvasObj != null && canvasObj.activeSelf)
        {
            // Smooth camera billboard rotation (eliminates parent transform rotation jitter)
            canvasObj.transform.rotation = Quaternion.LookRotation(camTransform.forward, camTransform.up);
        }

        float currentHealth = 0f;
        float maxHealth = 0f;

        if (targetUnit != null)
        {
            currentHealth = targetUnit.currentHealth;
            maxHealth = targetUnit.maxHealth;
            isSelected = SelectionManager.Instance != null && SelectionManager.Instance.SelectedUnits.Contains(targetUnit);
            if (targetUnit.IsDead)
            {
                Destroy(canvasObj);
                Destroy(this);
                return;
            }

            // Fog-of-War Visibility Check for enemy units
            string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
            bool isFriendly = (targetUnit.teamId == localTeam);
            bool isVisible = !targetUnit.IsGarrisoned && (isFriendly || FogOfWarManager.Instance == null ||
                FogOfWarManager.Instance.IsTileVisible(localTeam, targetUnit.transform.position));
            if (!isVisible) { if (canvasObj.activeSelf) canvasObj.SetActive(false); return; }

            // Update Value Badge (Military only)
            bool isMilitary = !(targetUnit is WorkerUnit);
            if (valueBadgeObj != null)
            {
                if (valueTimer > 0f) valueTimer -= Time.deltaTime;

                if (isMilitary && valueText != null)
                {
                    // Encodes value + reveal state so the badge string is rebuilt only on change.
                    bool revealed = isFriendly || targetUnit.isValueRevealed;
                    if (shownLanguage != GameSettings.Language) { shownLanguage = GameSettings.Language; shownValue = int.MinValue; }
                    int key = revealed ? targetUnit.unitValue * 4 + (isFriendly ? 1 : 2) : 3;
                    if (key != shownValue)
                    {
                        if (shownValue != int.MinValue) valueTimer = ValueShowSeconds;
                        // Number Essence feedback: a changed Value pulses the badge and floats the signed difference.
                        if (shownValue != int.MinValue && revealed && lastUnitValue != int.MinValue && targetUnit.unitValue != lastUnitValue)
                        {
                            int d = targetUnit.unitValue - lastUnitValue;
                            FloatingText.Show(canvasObj.transform.position + Vector3.up * 0.9f, d > 0 ? "+" + d : d.ToString(),
                                d > 0 ? new Color(0.45f, 0.95f, 0.5f) : new Color(1f, 0.6f, 0.2f), 3.6f);
                            var pulse = valueText.GetComponent<ResourceCounterTween>() ?? valueText.gameObject.AddComponent<ResourceCounterTween>();
                            pulse.Pulse();
                        }
                        if (revealed) lastUnitValue = targetUnit.unitValue;
                        shownValue = key;
                        if (isFriendly)
                        {
                            valueText.text = ValueLabel(targetUnit.teamId, targetUnit.unitValue);
                            valueText.color = new Color(1f, 0.88f, 0.25f); // Golden yellow
                        }
                        else if (revealed)
                        {
                            // Section 26: Value is hidden unless revealed by MEASURE or combat
                            valueText.text = ValueLabel(targetUnit.teamId, targetUnit.unitValue);
                            valueText.color = new Color(1f, 0.4f, 0.3f); // Threat orange-red
                        }
                        else
                        {
                            valueText.text = ValueLabel(targetUnit.teamId, null);
                            valueText.color = new Color(0.9f, 0.75f, 0.35f); // Mystery question mark
                        }
                    }
                }
                bool showBadge = isMilitary && (valueTimer > 0f || AoEHUDManager.OperationTargeting);
                if (valueBadgeObj.activeSelf != showBadge) valueBadgeObj.SetActive(showBadge);
            }
        }
        else if (targetBuilding != null)
        {
            currentHealth = targetBuilding.currentHealth;
            maxHealth = targetBuilding.maxHealth;
            isSelected = SelectionManager.Instance != null && SelectionManager.Instance.SelectedBuilding == targetBuilding;
            if (targetBuilding.IsDestroyed)
            {
                Destroy(canvasObj);
                Destroy(this);
                return;
            }

            // Fog-of-War Visibility Check for enemy buildings
            string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
            bool isFriendly = (targetBuilding.teamId == localTeam);
            if (!isFriendly && FogOfWarManager.Instance != null)
            {
                bool inFog = !FogOfWarManager.Instance.IsBuildingVisible(localTeam, targetBuilding);
                if (inFog) { if (canvasObj.activeSelf) canvasObj.SetActive(false); return; }
            }

            if (valueBadgeObj != null && valueBadgeObj.activeSelf)
            {
                valueBadgeObj.SetActive(false);
            }
        }
        else
        {
            return;
        }

        // Detect damage taken
        string owner = targetUnit != null ? targetUnit.teamId : targetBuilding.teamId;
        string teamLabel = TeamColors.PlayerLabel(owner);
        if (teamText.text != teamLabel) teamText.text = teamLabel;
        if (currentHealth != lastHealth)
        {
            if (currentHealth < lastHealth)
            {
                showTimer = 4.0f; // Stay visible for 4 seconds after hit
                FloatingText.Show(canvasObj.transform.position + Vector3.up * 0.4f, "-" + Mathf.RoundToInt(lastHealth - currentHealth), new Color(1f, 0.3f, 0.25f));
            }
            lastHealth = currentHealth;
        }

        // Update Health Bar fill and color
        if (fillImage != null)
        {
            float ratio = maxHealth > 0 ? Mathf.Clamp01(currentHealth / maxHealth) : 1f;
            fillRect.anchorMax = new Vector2(ratio, 1f);

            // Butter smooth color gradient: Green -> Amber -> Red
            if (ratio > 0.6f)
                fillImage.color = Color.Lerp(new Color(0.9f, 0.8f, 0.1f), new Color(0.18f, 0.85f, 0.3f), (ratio - 0.6f) / 0.4f);
            else
                fillImage.color = Color.Lerp(new Color(0.85f, 0.15f, 0.15f), new Color(0.9f, 0.8f, 0.1f), ratio / 0.6f);
        }

        // Health bar visibility: show if selected, damaged recently, or wounded
        if (showTimer > 0f) showTimer -= Time.deltaTime;
        bool shouldShowHealth = isSelected || showTimer > 0f || (currentHealth < maxHealth);

        if (healthCanvasGroup != null)
        {
            float targetAlpha = shouldShowHealth ? 1f : 0f;
            healthCanvasGroup.alpha = Mathf.MoveTowards(healthCanvasGroup.alpha, targetAlpha, Time.deltaTime * 6f);
        }

        // An idle world-space canvas still costs a batch and layout per unit: keep it off while it shows nothing.
        bool hasContent = healthCanvasGroup.alpha > 0f || (valueBadgeObj != null && valueBadgeObj.activeSelf);
        if (canvasObj.activeSelf != hasContent) canvasObj.SetActive(hasContent);
    }

    private static string ValueLabel(string team, int? value) => UiText.Format("unit.might.badge", TeamColors.PlayerLabel(team), value.HasValue ? value.Value.ToString() : "?");
}

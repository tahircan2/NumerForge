using UnityEngine;
using UnityEngine.UI;
using System.Linq;

/// <summary>
/// Overhead billboard health bar and Arithmetic Value badge for units and buildings.
/// Master Spec Section 26, 27, 28:
/// - Military units always display 3D World-Space Value badge: [V: 2], [V: 4], etc.
/// - Workers and Buildings have no Value badge.
/// - Enemy unit Value is hidden ([V: ?]) until revealed by MEASURE operation or direct combat.
/// - Billboarded to main camera.
/// </summary>
public class WorldHealthBar : MonoBehaviour
{
    private Unit targetUnit;
    private Building targetBuilding;
    private Transform camTransform;

    private GameObject canvasObj;
    private Slider healthSlider;
    private Image fillImage;
    private CanvasGroup healthCanvasGroup;

    // Value Badge UI components
    private GameObject valueBadgeObj;
    private Text valueText;
    private Image valueBadgeBg;

    private float lastHealth;
    private int shownValue = int.MinValue;
    private float showTimer = 0f;
    private bool isSelected = false;

    public void Initialize(Unit unit)
    {
        targetUnit = unit;
        lastHealth = unit.currentHealth;
        SetupCanvas(unit.transform, 2.3f);
    }

    public void Initialize(Building building)
    {
        targetBuilding = building;
        lastHealth = building.currentHealth;
        SetupCanvas(building.transform, 3.6f);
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
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImage.fillAmount = 1f;
        fillImage.color = new Color(0.2f, 0.85f, 0.3f); // Healthy green
        fillImage.raycastTarget = false;

        // 2. Value Badge (Master Spec Section 26 & 27: Distinct badge for military units)
        valueBadgeObj = new GameObject("ValueBadge");
        valueBadgeObj.transform.SetParent(canvasObj.transform, false);
        RectTransform badgeRT = valueBadgeObj.AddComponent<RectTransform>();
        badgeRT.anchoredPosition = new Vector2(0, 11);
        badgeRT.sizeDelta = new Vector2(58, 16);

        valueBadgeBg = valueBadgeObj.AddComponent<Image>();
        valueBadgeBg.color = new Color(0.06f, 0.08f, 0.12f, 0.95f);
        Outline vOut = valueBadgeObj.AddComponent<Outline>();
        vOut.effectColor = new Color(0.85f, 0.72f, 0.35f, 0.95f);
        vOut.effectDistance = new Vector2(1f, -1f);

        GameObject textObj = new GameObject("ValueText");
        textObj.transform.SetParent(valueBadgeObj.transform, false);
        RectTransform textRT = textObj.AddComponent<RectTransform>();
        textRT.anchorMin = Vector2.zero;
        textRT.anchorMax = Vector2.one;
        textRT.sizeDelta = Vector2.zero;

        valueText = textObj.AddComponent<Text>();
        valueText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (valueText.font == null) valueText.font = Font.CreateDynamicFontFromOSFont("Arial", 12);
        valueText.fontSize = 12;
        valueText.fontStyle = FontStyle.Bold;
        valueText.alignment = TextAnchor.MiddleCenter;
        valueText.color = new Color(1f, 0.88f, 0.25f);
        valueText.text = "[V: 2]";

        Outline tOut = textObj.AddComponent<Outline>();
        tOut.effectColor = Color.black;
        tOut.effectDistance = new Vector2(1f, -1f);

        // Only military units possess an Arithmetic Value badge
        bool isMilitary = (targetUnit != null && !(targetUnit is WorkerUnit));
        valueBadgeObj.SetActive(isMilitary);
    }

    private void LateUpdate()
    {
        if (camTransform == null && Camera.main != null)
        {
            camTransform = Camera.main.transform;
        }

        if (camTransform != null && canvasObj != null)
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
            if (!isFriendly && FogOfWarManager.Instance != null)
            {
                bool isVisible = FogOfWarManager.Instance.IsTileVisible(localTeam, targetUnit.transform.position);
                if (canvasObj.activeSelf != isVisible)
                {
                    canvasObj.SetActive(isVisible);
                }
                if (!isVisible) return;
            }

            // Update Value Badge (Military only)
            bool isMilitary = !(targetUnit is WorkerUnit);
            if (valueBadgeObj != null)
            {
                if (valueBadgeObj.activeSelf != isMilitary) valueBadgeObj.SetActive(isMilitary);

                if (isMilitary && valueText != null)
                {
                    // Encodes value + reveal state so the badge string is rebuilt only on change.
                    bool revealed = isFriendly || targetUnit.isValueRevealed;
                    int key = revealed ? targetUnit.unitValue * 4 + (isFriendly ? 1 : 2) : 3;
                    if (key != shownValue)
                    {
                        shownValue = key;
                        if (isFriendly)
                        {
                            valueText.text = $"[V: {targetUnit.unitValue}]";
                            valueText.color = new Color(1f, 0.88f, 0.25f); // Golden yellow
                        }
                        else if (revealed)
                        {
                            // Section 26: Value is hidden unless revealed by MEASURE or combat
                            valueText.text = $"[V: {targetUnit.unitValue}]";
                            valueText.color = new Color(1f, 0.4f, 0.3f); // Threat orange-red
                        }
                        else
                        {
                            valueText.text = "[V: ?]";
                            valueText.color = new Color(0.9f, 0.75f, 0.35f); // Mystery question mark
                        }
                    }
                }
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
                bool inFog = !FogOfWarManager.Instance.IsTileVisible(localTeam, targetBuilding.transform.position);
                if (canvasObj.activeSelf == inFog)
                {
                    canvasObj.SetActive(!inFog);
                }
                if (inFog) return;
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
        if (currentHealth < lastHealth)
        {
            showTimer = 4.0f; // Stay visible for 4 seconds after hit
            lastHealth = currentHealth;
        }

        // Update Health Bar fill and color
        if (fillImage != null)
        {
            float ratio = maxHealth > 0 ? Mathf.Clamp01(currentHealth / maxHealth) : 1f;
            fillImage.fillAmount = ratio;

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
    }
}

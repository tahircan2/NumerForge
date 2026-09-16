using UnityEngine;
using UnityEngine.UI;
using System.Linq;

/// <summary>
/// Overhead billboard health bar and Arithmetic Value badge for units and buildings.
/// Age of Empires aesthetic: clean, responsive, billboarded to main camera.
/// </summary>
public class WorldHealthBar : MonoBehaviour
{
    private Unit targetUnit;
    private Building targetBuilding;
    private Transform camTransform;

    private GameObject canvasObj;
    private Slider healthSlider;
    private Image fillImage;
    private Text valueText;
    private CanvasGroup canvasGroup;

    private float lastHealth;
    private float maxHealth = 100f;
    private float showTimer = 0f;
    private bool isSelected = false;

    public void Initialize(Unit unit)
    {
        targetUnit = unit;
        maxHealth = unit.maxHealth;
        lastHealth = unit.currentHealth;
        SetupCanvas(unit.transform, 2.2f);
    }

    public void Initialize(Building building)
    {
        targetBuilding = building;
        maxHealth = building.maxHealth;
        lastHealth = building.currentHealth;
        SetupCanvas(building.transform, 3.5f);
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

        canvasGroup = canvasObj.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f; // Hidden until damaged or selected

        RectTransform canvasRT = canvasObj.GetComponent<RectTransform>();
        canvasRT.sizeDelta = new Vector2(120, 24);

        // Background bar (Dark border)
        GameObject bgObj = new GameObject("Bar_BG");
        bgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform bgRT = bgObj.AddComponent<RectTransform>();
        bgRT.sizeDelta = new Vector2(104, 12);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.05f, 0.05f, 0.08f, 0.9f);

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
        fillRT.sizeDelta = Vector2.zero;
        fillImage = fillObj.AddComponent<Image>();
        fillImage.color = new Color(0.2f, 0.85f, 0.3f); // Healthy green

        // Slider component
        healthSlider = bgObj.AddComponent<Slider>();
        healthSlider.targetGraphic = fillImage;
        healthSlider.fillRect = fillRT;
        healthSlider.minValue = 0f;
        healthSlider.maxValue = maxHealth;
        healthSlider.value = lastHealth;

        // Value text badge (Arithmetic Value)
        GameObject textObj = new GameObject("ValueBadge_Text");
        textObj.transform.SetParent(canvasObj.transform, false);
        RectTransform textRT = textObj.AddComponent<RectTransform>();
        textRT.anchoredPosition = new Vector2(0, 14);
        textRT.sizeDelta = new Vector2(100, 16);

        valueText = textObj.AddComponent<Text>();
        valueText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (valueText.font == null) valueText.font = Font.CreateDynamicFontFromOSFont("Arial", 11);
        valueText.fontSize = 11;
        valueText.alignment = TextAnchor.MiddleCenter;
        valueText.color = new Color(1f, 0.9f, 0.5f); // Subtle gold
        valueText.text = "V: 1.0";
    }

    private void LateUpdate()
    {
        if (camTransform == null && Camera.main != null)
        {
            camTransform = Camera.main.transform;
        }

        if (camTransform != null && canvasObj != null)
        {
            // Billboard rotation towards camera
            canvasObj.transform.rotation = camTransform.rotation;
        }

        float currentHealth = 0f;
        float arithmeticValue = 1f;

        if (targetUnit != null)
        {
            currentHealth = targetUnit.currentHealth;
            arithmeticValue = targetUnit.arithmeticValue;
            isSelected = SelectionManager.Instance != null && SelectionManager.Instance.SelectedUnits.Contains(targetUnit);
            if (targetUnit.IsDead)
            {
                Destroy(canvasObj);
                Destroy(this);
                return;
            }
        }
        else if (targetBuilding != null)
        {
            currentHealth = targetBuilding.currentHealth;
            isSelected = SelectionManager.Instance != null && SelectionManager.Instance.SelectedBuilding == targetBuilding;
            if (targetBuilding.IsDestroyed)
            {
                Destroy(canvasObj);
                Destroy(this);
                return;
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

        if (healthSlider != null)
        {
            healthSlider.value = currentHealth;

            // Color gradient: Green -> Amber -> Red
            float ratio = maxHealth > 0 ? (currentHealth / maxHealth) : 1f;
            if (ratio > 0.6f)
                fillImage.color = Color.Lerp(new Color(0.9f, 0.8f, 0.1f), new Color(0.18f, 0.85f, 0.3f), (ratio - 0.6f) / 0.4f);
            else
                fillImage.color = Color.Lerp(new Color(0.85f, 0.15f, 0.15f), new Color(0.9f, 0.8f, 0.1f), ratio / 0.6f);
        }

        if (valueText != null)
        {
            valueText.text = $"V: {arithmeticValue:F1}";
        }

        // Visibility handling: show if selected, damaged recently, or hovering
        if (showTimer > 0f) showTimer -= Time.deltaTime;
        bool shouldShow = isSelected || showTimer > 0f || (currentHealth < maxHealth);

        if (canvasGroup != null)
        {
            float targetAlpha = shouldShow ? 1f : 0f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, Time.deltaTime * 6f);
        }
    }
}

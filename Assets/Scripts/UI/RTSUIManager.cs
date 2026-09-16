using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RTSUIManager : MonoBehaviour
{
    [Header("Resource Display")]
    public Text foodText;
    public Text woodText;
    public Text goldText;
    public Text popText;

    [Header("Selection Info")]
    public Text selectionInfoText;

    [Header("Building Training Buttons")]
    public Button trainWorkerBtn;
    public Button trainSpearmanBtn;
    public Button trainArcherBtn;

    [Header("Selected Building Target References")]
    public TownCenter activeTownCenter;
    public Barracks activeBarracks;
    public ArcheryRange activeArcheryRange;

    private void Start()
    {
        if (PlayerEconomy.Instance != null)
        {
            PlayerEconomy.Instance.OnResourcesChanged += UpdateResourceUI;
            UpdateResourceUI();
        }

        if (trainWorkerBtn != null) trainWorkerBtn.onClick.AddListener(OnTrainWorkerClicked);
        if (trainSpearmanBtn != null) trainSpearmanBtn.onClick.AddListener(OnTrainSpearmanClicked);
        if (trainArcherBtn != null) trainArcherBtn.onClick.AddListener(OnTrainArcherClicked);
    }

    private void Update()
    {
        UpdateSelectionUI();
    }

    private void UpdateResourceUI()
    {
        if (PlayerEconomy.Instance == null) return;

        if (foodText != null) foodText.text = $"Food: {PlayerEconomy.Instance.food}";
        if (woodText != null) woodText.text = $"Wood: {PlayerEconomy.Instance.wood}";
        if (goldText != null) goldText.text = $"Gold: {PlayerEconomy.Instance.gold}";
        if (popText != null) popText.text = $"Pop: {PlayerEconomy.Instance.currentPopulation}/{PlayerEconomy.Instance.maxPopulation}";
    }

    private void UpdateSelectionUI()
    {
        if (selectionInfoText == null || SelectionManager.Instance == null) return;

        int unitCount = SelectionManager.Instance.SelectedUnits.Count;
        Building building = SelectionManager.Instance.SelectedBuilding;
        ResourceNode resNode = SelectionManager.Instance.SelectedResourceNode;
        Unit enemyUnit = SelectionManager.Instance.SelectedEnemyUnit;

        if (unitCount == 1)
        {
            var u = SelectionManager.Instance.SelectedUnits[0];
            selectionInfoText.text = $"{u.unitType} (HP: {u.currentHealth}/{u.maxHealth})";
        }
        else if (unitCount > 1)
        {
            selectionInfoText.text = $"{unitCount} units selected";
        }
        else if (building != null)
        {
            selectionInfoText.text = $"{building.buildingType} [{building.teamId}] (HP: {building.currentHealth}/{building.maxHealth})";
        }
        else if (resNode != null)
        {
            selectionInfoText.text = $"Resource: {resNode.resourceType} ({resNode.amountRemaining}/{resNode.maxAmount})";
        }
        else if (enemyUnit != null)
        {
            selectionInfoText.text = $"Enemy {enemyUnit.unitType} [{enemyUnit.teamId}] (HP: {enemyUnit.currentHealth}/{enemyUnit.maxHealth})";
        }
        else
        {
            selectionInfoText.text = "No items selected";
        }
    }

    private void OnTrainWorkerClicked()
    {
        if (activeTownCenter == null) activeTownCenter = FindAnyObjectByType<TownCenter>();
        if (activeTownCenter != null)
        {
            bool success = activeTownCenter.TrainWorker();
            Debug.Log($"[UI] Train Worker: {(success ? "Queued" : "Failed (Not enough resources or pop cap)")}");
        }
    }

    private void OnTrainSpearmanClicked()
    {
        if (activeBarracks == null) activeBarracks = FindAnyObjectByType<Barracks>();
        if (activeBarracks != null)
        {
            bool success = activeBarracks.TrainSpearman();
            Debug.Log($"[UI] Train Spearman: {(success ? "Queued" : "Failed")}");
        }
    }

    private void OnTrainArcherClicked()
    {
        if (activeArcheryRange == null) activeArcheryRange = FindAnyObjectByType<ArcheryRange>();
        if (activeArcheryRange != null)
        {
            bool success = activeArcheryRange.TrainArcher();
            Debug.Log($"[UI] Train Archer: {(success ? "Queued" : "Failed")}");
        }
    }
}

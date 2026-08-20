using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum GardenInteractionMode
{
    Plow,
    Plant,
    Water,
    Harvest
}

[DisallowMultipleComponent]
public sealed class GardenGameManager : MonoBehaviour
{
    [Header("Expandable Garden Grid")]
    [SerializeField, Min(1)] private int startingGardenSize = 10;
    [SerializeField, Min(1)] private int maximumGardenSize = 20;
    [SerializeField, Min(1)] private int expansionSizeStep = 2;
    [SerializeField, Min(0)] private int firstExpansionCrystalCost = 50;
    [SerializeField, Min(1f)] private float expansionCostMultiplier = 1.5f;
    [SerializeField, Min(0.1f)] private float cellSize = 1f;
    [SerializeField, Min(0.05f)] private float fallbackCubeHeight = 0.35f;
    [SerializeField] private GameObject earthCubePrefab;
    [SerializeField] private GameObject plowedGroundCubePrefab;

    [Header("Crops")]
    [SerializeField] private GardenCropCatalog cropCatalog;
    [SerializeField] private GameObject waterBarPrefab;
    [SerializeField] private GameObject cropStatusLabelPrefab;
    [SerializeField, Range(0.05f, 1f)] private float minimumPlantScale = 0.35f;
    [SerializeField, Min(0.1f)] private float cropStatusLabelHeight = 1.8f;

    [Header("Real-Time Watering")]
    [SerializeField, Min(0f)] private float waterLossPercentPerRealDay = 10f;
    [SerializeField, Min(0.1f)] private float stateRefreshIntervalSeconds = 1f;

    [Header("Garden Scene")]
    [SerializeField] private Camera gardenCamera;
    [SerializeField] private Light gardenLight;
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Header("Garden Player")]
    [SerializeField] private GameObject gardenPlayerPrefab;
    [SerializeField] private Transform gardenPlayerSpawnPoint;
    [SerializeField, Min(0.1f)] private float gardenPlayerMoveSpeed = 4f;
    [SerializeField, Min(0.1f)] private float gardenInteractionDistance = 3f;
    [SerializeField, Min(0f)] private float gardenPlayerBoundaryPadding = 0.35f;

    [Header("Garden Action Effects")]
    [SerializeField] private GameObject plowParticleEffectPrefab;
    [SerializeField] private GameObject plantParticleEffectPrefab;
    [SerializeField] private GameObject waterParticleEffectPrefab;
    [SerializeField] private GameObject harvestParticleEffectPrefab;
    [SerializeField, Min(0f)] private float actionParticleEffectHeightOffset = 0.02f;
    [SerializeField, Min(0.1f)] private float actionParticleEffectFallbackLifetime = 4f;

    [Header("Optional Manual UI")]
    [SerializeField] private Button plowButton;
    [SerializeField] private Button waterButton;
    [SerializeField] private Button harvestButton;
    [SerializeField] private Button expandGardenButton;
    [SerializeField] private Button returnButton;
    [SerializeField] private TMP_Text resourcesText;
    [SerializeField] private TMP_Text gardenSizeText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Transform shopButtonContainer;
    [SerializeField] private Button shopButtonPrefab;
    [SerializeField] private Transform seedButtonContainer;
    [SerializeField] private Button seedButtonPrefab;

    private readonly Dictionary<Vector2Int, GardenPlotSaveData> plotStates =
        new Dictionary<Vector2Int, GardenPlotSaveData>();
    private readonly List<GameObject> generatedUiObjects = new List<GameObject>();
    private readonly Dictionary<string, Material> fallbackPlantMaterials =
        new Dictionary<string, Material>();
    private readonly Dictionary<string, Button> seedButtonsByCropId =
        new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Button, Outline> selectionButtonOutlines =
        new Dictionary<Button, Outline>();
    private readonly RaycastHit[] plotRaycastHits = new RaycastHit[16];

    private GardenPlotCell[,] plotCells;
    private Transform gridRoot;
    private Material fallbackEarthMaterial;
    private Material fallbackPlowedEarthMaterial;
    private Material fallbackWaterBackgroundMaterial;
    private Material fallbackWaterFillMaterial;
    private Material fallbackGardenPlayerMaterial;
    private Material fallbackHoverHighlightMaterial;
    private Material fallbackFocusedHighlightMaterial;
    private GardenInteractionMode interactionMode = GardenInteractionMode.Plow;
    private string selectedCropId;
    private Vector2Int? selectedPlotCoordinate;
    private float nextStateRefreshTime;
    private int gridWidth;
    private int gridDepth;
    private int currentGardenSize;
    private int currentExpansionLevel;
    private GardenLocalPlayerController gardenPlayerController;
    private GardenMobileControls gardenMobileControls;
    private GardenPlotCell hoveredPlotCell;

    private static readonly Color SelectedButtonOutlineColor =
        new Color(0.10f, 0.86f, 0.96f, 1f);
    private static readonly Vector2 SelectedButtonOutlineDistance = new Vector2(3f, -3f);

    public IReadOnlyList<GardenCropDefinition> Crops =>
        GardenCropCatalogResolver.GetCrops(cropCatalog);

    private void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        startingGardenSize = Mathf.Max(1, startingGardenSize);
        maximumGardenSize = Mathf.Max(startingGardenSize, maximumGardenSize);
        expansionSizeStep = Mathf.Max(1, expansionSizeStep);
        firstExpansionCrystalCost = Mathf.Max(0, firstExpansionCrystalCost);
        expansionCostMultiplier = Mathf.Max(1f, expansionCostMultiplier);
        cellSize = Mathf.Max(0.1f, cellSize);
        fallbackCubeHeight = Mathf.Max(0.05f, fallbackCubeHeight);
        minimumPlantScale = Mathf.Clamp(minimumPlantScale, 0.05f, 1f);
        cropStatusLabelHeight = Mathf.Max(0.1f, cropStatusLabelHeight);
        waterLossPercentPerRealDay = Mathf.Max(0f, waterLossPercentPerRealDay);
        gardenPlayerMoveSpeed = Mathf.Max(0.1f, gardenPlayerMoveSpeed);
        gardenInteractionDistance = Mathf.Max(0.1f, gardenInteractionDistance);
        gardenPlayerBoundaryPadding = Mathf.Max(0f, gardenPlayerBoundaryPadding);
        actionParticleEffectHeightOffset = Mathf.Max(0f, actionParticleEffectHeightOffset);
        actionParticleEffectFallbackLifetime = Mathf.Max(0.1f, actionParticleEffectFallbackLifetime);

        GardenCropCatalogResolver.RegisterCatalog(cropCatalog);
        CreateFallbackMaterials();
        EnsureCameraAndLighting();
        currentGardenSize = GardenPlayerProgress.GetUnlockedGardenSize(
            startingGardenSize,
            maximumGardenSize);
        currentExpansionLevel = GardenPlayerProgress.GetGardenExpansionLevel();
        gridWidth = currentGardenSize;
        gridDepth = currentGardenSize;
        LoadPersistedPlots();
        BuildGrid();
        EnsureLocalPlayer();
        EnsureMobileControls();
        EnsureUi();
        BindUi();
        RebuildDynamicUi();
        RefreshUi();
        SetStatus("Select Plow, then click a ground cube to prepare a plot.");
    }

    private void Update()
    {
        UpdateHoveredPlot();
        HandlePlotClick();

        if (Time.unscaledTime < nextStateRefreshTime)
        {
            return;
        }

        nextStateRefreshTime = Time.unscaledTime + stateRefreshIntervalSeconds;
        RefreshPlotTime();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
        {
            RefreshPlotTime();
        }
    }

    private void OnApplicationQuit()
    {
        RefreshPlotTime();
    }

    private void OnDestroy()
    {
        DestroyMaterial(fallbackEarthMaterial);
        DestroyMaterial(fallbackPlowedEarthMaterial);
        DestroyMaterial(fallbackWaterBackgroundMaterial);
        DestroyMaterial(fallbackWaterFillMaterial);
        DestroyMaterial(fallbackGardenPlayerMaterial);
        DestroyMaterial(fallbackHoverHighlightMaterial);
        DestroyMaterial(fallbackFocusedHighlightMaterial);

        foreach (Material material in fallbackPlantMaterials.Values)
        {
            DestroyMaterial(material);
        }
    }

    public void SelectPlow()
    {
        interactionMode = GardenInteractionMode.Plow;
        selectedCropId = null;
        RefreshSelectionHighlights();
        SetStatus("Plow selected. Click an earth cube to prepare it for planting.");
    }

    public void SelectWater()
    {
        interactionMode = GardenInteractionMode.Water;
        selectedCropId = null;
        RefreshSelectionHighlights();
        SetStatus("Water selected. Click a planted crop to spend one water and fill its water bar.");
    }

    public void SelectHarvest()
    {
        interactionMode = GardenInteractionMode.Harvest;
        selectedCropId = null;
        RefreshSelectionHighlights();
        SetStatus("Harvest selected. Click a fully grown crop to collect it.");
    }

    public string GetMobileActionLabel()
    {
        switch (interactionMode)
        {
            case GardenInteractionMode.Plow:
                return "PLOW";
            case GardenInteractionMode.Plant:
                return "PLANT";
            case GardenInteractionMode.Water:
                return "WATER";
            case GardenInteractionMode.Harvest:
                return "HARVEST";
            default:
                return "ACTION";
        }
    }

    public bool TryInteractAtScreenPosition(Vector2 screenPosition)
    {
        GardenPlotCell cell = GetPlotUnderPointer(screenPosition, true);
        return TryInteractWithPlot(cell);
    }

    public void SelectSeed(string cropId)
    {
        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, cropId);

        if (crop == null)
        {
            SetStatus("That seed is not available in the current crop catalog.");
            return;
        }

        if (GardenPlayerProgress.GetSeedCount(crop.CropId) <= 0)
        {
            SetStatus($"You do not own any {crop.DisplayName} seeds.");
            return;
        }

        interactionMode = GardenInteractionMode.Plant;
        selectedCropId = crop.CropId;
        RefreshSelectionHighlights();
        SetStatus($"{crop.DisplayName} selected. Click a plowed, empty plot to plant it.");
    }

    public void BuySeed(string cropId)
    {
        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, cropId);

        if (GardenPlayerProgress.TryBuySeeds(crop, 1, out string message))
        {
            RebuildDynamicUi();
            RefreshUi();
        }

        SetStatus(message);
    }

    public void ExpandGarden()
    {
        if (currentGardenSize >= maximumGardenSize)
        {
            SetStatus("The garden is already fully expanded.");
            return;
        }

        int nextGardenSize = Mathf.Min(
            maximumGardenSize,
            currentGardenSize + expansionSizeStep);
        int crystalCost = GetNextExpansionCrystalCost();

        if (!GardenPlayerProgress.TryUnlockGardenExpansion(
                nextGardenSize,
                currentExpansionLevel + 1,
                crystalCost,
                out string message))
        {
            SetStatus(message);
            return;
        }

        currentGardenSize = nextGardenSize;
        currentExpansionLevel++;
        gridWidth = currentGardenSize;
        gridDepth = currentGardenSize;
        selectedPlotCoordinate = null;
        hoveredPlotCell = null;
        BuildGrid();
        ConfigureGardenPlayer(false);
        RefreshUi();
        SetStatus(message);
    }

    public void ReturnToMainMenu()
    {
        if (!Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            SetStatus($"Add {mainMenuSceneName} to Build Settings before returning to the menu.");
            return;
        }

        SceneManager.LoadScene(mainMenuSceneName);
    }

    private void EnsureCameraAndLighting()
    {
        if (gardenCamera == null)
        {
            gardenCamera = Camera.main;
        }

        if (gardenCamera == null)
        {
            GameObject cameraObject = new GameObject("Garden Camera");
            cameraObject.tag = "MainCamera";
            gardenCamera = cameraObject.AddComponent<Camera>();
            gardenCamera.clearFlags = CameraClearFlags.Skybox;
            gardenCamera.fieldOfView = 52f;
        }

        if (gardenLight == null)
        {
            GameObject lightObject = new GameObject("Garden Directional Light");
            gardenLight = lightObject.AddComponent<Light>();
            gardenLight.type = LightType.Directional;
            gardenLight.intensity = 1.1f;
            gardenLight.color = new Color(1f, 0.95f, 0.82f);
            gardenLight.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
        }
    }

    private void EnsureLocalPlayer()
    {
        gardenPlayerController = FindFirstObjectByType<GardenLocalPlayerController>();
        bool shouldPlaceAtSpawn = gardenPlayerController == null;

        if (gardenPlayerController == null)
        {
            GameObject playerObject = gardenPlayerPrefab != null
                ? Instantiate(gardenPlayerPrefab)
                : CreateFallbackGardenPlayer();
            gardenPlayerController = playerObject.GetComponent<GardenLocalPlayerController>();

            if (gardenPlayerController == null)
            {
                gardenPlayerController = playerObject.AddComponent<GardenLocalPlayerController>();
            }
        }

        ConfigureGardenPlayer(shouldPlaceAtSpawn);
    }

    private GameObject CreateFallbackGardenPlayer()
    {
        GameObject playerObject = new GameObject("Garden Player");
        CharacterController characterController = playerObject.AddComponent<CharacterController>();
        characterController.center = Vector3.up * 0.9f;
        characterController.height = 1.8f;
        characterController.radius = 0.35f;

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        visual.name = "Garden Player Placeholder";
        visual.transform.SetParent(playerObject.transform, false);
        visual.transform.localPosition = Vector3.up * 0.9f;
        visual.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
        Destroy(visual.GetComponent<Collider>());

        Renderer renderer = visual.GetComponent<Renderer>();

        if (renderer != null)
        {
            fallbackGardenPlayerMaterial = CreateMaterial(new Color(0.16f, 0.48f, 0.78f));
            renderer.sharedMaterial = fallbackGardenPlayerMaterial;
        }

        return playerObject;
    }

    private void ConfigureGardenPlayer(bool shouldPlaceAtSpawn)
    {
        if (gardenPlayerController == null)
        {
            return;
        }

        float halfWidth = (gridWidth - 1) * cellSize * 0.5f + gardenPlayerBoundaryPadding;
        float halfDepth = (gridDepth - 1) * cellSize * 0.5f + gardenPlayerBoundaryPadding;
        gardenPlayerController.Configure(
            gardenCamera,
            new Vector2(-halfWidth, -halfDepth),
            new Vector2(halfWidth, halfDepth),
            gardenPlayerMoveSpeed,
            gardenInteractionDistance);

        if (shouldPlaceAtSpawn)
        {
            Vector3 spawnPosition = gardenPlayerSpawnPoint != null
                ? gardenPlayerSpawnPoint.position
                : new Vector3(0f, 0f, -((gridDepth - 1) * cellSize * 0.5f));
            gardenPlayerController.Teleport(spawnPosition);
        }

        gardenMobileControls?.Configure(this, gardenPlayerController);
    }

    private void EnsureMobileControls()
    {
        if (!MobileGameplayControls.ShouldShowForCurrentDevice())
        {
            return;
        }

        gardenMobileControls = FindFirstObjectByType<GardenMobileControls>();

        if (gardenMobileControls == null)
        {
            gardenMobileControls = gameObject.AddComponent<GardenMobileControls>();
        }

        gardenMobileControls.Configure(this, gardenPlayerController);
    }

    private void CreateFallbackMaterials()
    {
        fallbackEarthMaterial = CreateMaterial(new Color(0.40f, 0.25f, 0.10f));
        fallbackPlowedEarthMaterial = CreateMaterial(new Color(0.25f, 0.12f, 0.05f));
        fallbackWaterBackgroundMaterial = CreateMaterial(new Color(0.06f, 0.10f, 0.15f));
        fallbackWaterFillMaterial = CreateMaterial(new Color(0.12f, 0.58f, 1f));
        fallbackHoverHighlightMaterial = CreateMaterial(new Color(1f, 0.78f, 0.12f));
        fallbackFocusedHighlightMaterial = CreateMaterial(new Color(0.10f, 0.86f, 0.96f));
    }

    private void LoadPersistedPlots()
    {
        List<GardenPlotSaveData> savedPlots = GardenPlayerProgress.LoadPlotsAndAdvanceTime(
            waterLossPercentPerRealDay,
            DateTime.UtcNow);
        ApplyPlotStates(savedPlots);
    }

    private void BuildGrid()
    {
        if (gridRoot != null)
        {
            gridRoot.gameObject.SetActive(false);
            Destroy(gridRoot.gameObject);
        }

        plotCells = new GardenPlotCell[gridWidth, gridDepth];
        GameObject gridRootObject = new GameObject("Garden Grid");
        gridRootObject.transform.SetParent(transform, false);
        gridRoot = gridRootObject.transform;

        for (int x = 0; x < gridWidth; x++)
        {
            for (int z = 0; z < gridDepth; z++)
            {
                Vector2Int coordinate = new Vector2Int(x, z);
                GameObject cellObject = new GameObject($"Garden Plot {x}_{z}");
                cellObject.transform.SetParent(gridRootObject.transform, false);
                cellObject.transform.localPosition = GetPlotWorldPosition(coordinate);

                GardenPlotCell cell = cellObject.AddComponent<GardenPlotCell>();
                cell.Initialize(coordinate);
                plotCells[x, z] = cell;
                RefreshCellVisual(cell);
            }
        }
    }

    private void HandlePlotClick()
    {
        bool usedGamepadSelection = Gamepad.current?.buttonSouth.wasPressedThisFrame == true;

        if ((!Input.GetMouseButtonDown(0) && !usedGamepadSelection) ||
            (usedGamepadSelection && GamepadUiCursor.WasUiElementClickedThisFrame))
        {
            return;
        }

        if (!usedGamepadSelection && gardenMobileControls != null && gardenMobileControls.IsActive)
        {
            return;
        }

        Vector2 screenPosition = usedGamepadSelection
            ? GamepadUiCursor.CursorPosition
            : new Vector2(Input.mousePosition.x, Input.mousePosition.y);
        TryInteractAtScreenPosition(screenPosition);
    }

    private void UpdateHoveredPlot()
    {
        bool isUsingMobileControls = gardenMobileControls != null && gardenMobileControls.IsActive;
        Vector2? screenPosition = isUsingMobileControls
            ? gardenMobileControls.ActionTargetScreenPosition
            : null;
        GardenPlotCell nextHoveredCell = GetPlotUnderPointer(screenPosition, isUsingMobileControls);

        if (ReferenceEquals(hoveredPlotCell, nextHoveredCell))
        {
            return;
        }

        GardenPlotCell previousHoveredCell = hoveredPlotCell;
        hoveredPlotCell = nextHoveredCell;
        RefreshCellHighlight(previousHoveredCell);
        RefreshCellHighlight(hoveredPlotCell);
    }

    private GardenPlotCell GetPlotUnderPointer(
        Vector2? pointerPosition = null,
        bool ignoreUi = false)
    {
        if (gardenCamera == null ||
            (!ignoreUi && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
        {
            return null;
        }

        Vector2 screenPosition = pointerPosition ??
            new Vector2(Input.mousePosition.x, Input.mousePosition.y);
        Ray ray = gardenCamera.ScreenPointToRay(screenPosition);
        int hitCount = Physics.RaycastNonAlloc(
            ray,
            plotRaycastHits,
            Mathf.Infinity,
            ~0,
            QueryTriggerInteraction.Ignore);
        GardenPlotCell closestPlot = null;
        float closestDistance = Mathf.Infinity;

        for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
        {
            RaycastHit hit = plotRaycastHits[hitIndex];
            GardenPlotCell plot = hit.collider != null
                ? hit.collider.GetComponentInParent<GardenPlotCell>()
                : null;

            if (plot != null && hit.distance < closestDistance)
            {
                closestPlot = plot;
                closestDistance = hit.distance;
            }
        }

        return closestPlot;
    }

    private bool IsWithinGardenInteractionRange(GardenPlotCell cell)
    {
        if (gardenPlayerController == null || cell == null)
        {
            return true;
        }

        Vector3 distance = cell.transform.position - gardenPlayerController.transform.position;
        distance.y = 0f;
        return distance.sqrMagnitude <=
            gardenPlayerController.InteractionDistance * gardenPlayerController.InteractionDistance;
    }

    private bool TryInteractWithPlot(GardenPlotCell cell)
    {
        if (cell == null)
        {
            return false;
        }

        if (!IsWithinGardenInteractionRange(cell))
        {
            SetStatus($"Move closer to this plot. Interaction range: {gardenInteractionDistance:0.0}.");
            return false;
        }

        GardenPlotCell previouslySelectedCell = selectedPlotCoordinate.HasValue
            ? GetPlotCell(selectedPlotCoordinate.Value)
            : null;
        selectedPlotCoordinate = cell.Coordinate;
        RefreshCellHighlight(previouslySelectedCell);
        RefreshCellHighlight(cell);
        RefreshPlotTime();
        HandlePlotInteraction(cell);
        return true;
    }

    private void HandlePlotInteraction(GardenPlotCell cell)
    {
        GardenPlotSaveData state = GetOrCreatePlotState(cell.Coordinate);

        switch (interactionMode)
        {
            case GardenInteractionMode.Plow:
                TryPlow(cell, state);
                break;
            case GardenInteractionMode.Plant:
                TryPlant(cell, state);
                break;
            case GardenInteractionMode.Water:
                TryWater(cell, state);
                break;
            case GardenInteractionMode.Harvest:
                TryHarvest(cell, state);
                break;
        }
    }

    private void PlayGardenPlowFeedback(GardenPlotCell cell)
    {
        gardenPlayerController?.PlayPlowingAnimation();
        AudioManager.PlaySound(AudioCue.GardenPlow);
        SpawnGardenActionEffect(cell, plowParticleEffectPrefab);
    }

    private void PlayGardenPlantFeedback(GardenPlotCell cell)
    {
        gardenPlayerController?.PlayPlantingAnimation();
        AudioManager.PlaySound(AudioCue.GardenPlant);
        SpawnGardenActionEffect(cell, plantParticleEffectPrefab);
    }

    private void PlayGardenWaterFeedback(GardenPlotCell cell)
    {
        gardenPlayerController?.PlayWateringAnimation();
        AudioManager.PlaySound(AudioCue.GardenWater);
        SpawnGardenActionEffect(cell, waterParticleEffectPrefab);
    }

    private void PlayGardenHarvestFeedback(GardenPlotCell cell)
    {
        gardenPlayerController?.PlayHarvestingAnimation();
        AudioManager.PlaySound(AudioCue.GardenHarvest);
        SpawnGardenActionEffect(cell, harvestParticleEffectPrefab);
    }

    private void SpawnGardenActionEffect(GardenPlotCell cell, GameObject particleEffectPrefab)
    {
        if (cell == null || particleEffectPrefab == null)
        {
            return;
        }

        GameObject effect = Instantiate(
            particleEffectPrefab,
            cell.GetGroundSurfacePosition() +
                (Vector3.up * actionParticleEffectHeightOffset),
            Quaternion.identity,
            transform);
        Destroy(effect, CalculateGardenActionEffectLifetime(effect));
    }

    private float CalculateGardenActionEffectLifetime(GameObject effect)
    {
        float lifetime = actionParticleEffectFallbackLifetime;

        foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = particleSystem.main;
            float particleLifetime = main.startDelay.constantMax +
                main.duration + main.startLifetime.constantMax;
            lifetime = Mathf.Max(lifetime, particleLifetime);
        }

        return Mathf.Max(0.1f, lifetime);
    }

    private void TryPlow(GardenPlotCell cell, GardenPlotSaveData state)
    {
        if (state.isPlowed)
        {
            SetStatus("That plot is already plowed.");
            return;
        }

        state.isPlowed = true;
        PersistPlotStates();
        RefreshCellVisual(cell);
        PlayGardenPlowFeedback(cell);
        SetStatus("Plot plowed. Select a seed to plant it.");
    }

    private void TryPlant(GardenPlotCell cell, GardenPlotSaveData state)
    {
        if (!state.isPlowed)
        {
            SetStatus("Plow this plot before planting a seed.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(state.cropId))
        {
            SetStatus("This plot already contains a crop.");
            return;
        }

        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, selectedCropId);

        if (crop == null || !GardenPlayerProgress.TryUseSeed(crop.CropId))
        {
            SetStatus("You need to select a seed that you own.");
            return;
        }

        state.cropId = crop.CropId;
        state.waterPercent = 0f;
        state.remainingGrowthSeconds = crop.GrowthDurationSeconds;
        PersistPlotStates();
        RefreshCellVisual(cell);
        RebuildDynamicUi();
        RefreshUi();
        PlayGardenPlantFeedback(cell);
        SetStatus($"{crop.DisplayName} planted. Water it with one water to start its timer.");
    }

    private void TryWater(GardenPlotCell cell, GardenPlotSaveData state)
    {
        if (string.IsNullOrWhiteSpace(state.cropId))
        {
            SetStatus("Plant a crop before using water on this plot.");
            return;
        }

        if (state.waterPercent >= 100f)
        {
            SetStatus("This crop already has a full water bar.");
            return;
        }

        if (!GardenPlayerProgress.TryUseWater())
        {
            SetStatus("You need one water from a game session to water this crop.");
            return;
        }

        state.waterPercent = 100f;
        PersistPlotStates();
        RefreshCellVisual(cell);
        RefreshUi();
        PlayGardenWaterFeedback(cell);
        SetStatus("Water bar filled. The growth timer is now running.");
    }

    private void TryHarvest(GardenPlotCell cell, GardenPlotSaveData state)
    {
        if (string.IsNullOrWhiteSpace(state.cropId))
        {
            SetStatus("There is no crop to harvest here.");
            return;
        }

        if (state.remainingGrowthSeconds > 0f)
        {
            SetStatus($"This crop still needs {FormatDuration(state.remainingGrowthSeconds)} to grow.");
            return;
        }

        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, state.cropId);
        string cropName = crop != null ? crop.DisplayName : state.cropId;
        int harvestAmount = crop != null ? crop.HarvestAmount : 1;
        GardenPlayerProgress.AddHarvestedCrop(state.cropId, harvestAmount);
        state.cropId = string.Empty;
        state.waterPercent = 0f;
        state.remainingGrowthSeconds = 0f;
        PersistPlotStates();
        RefreshCellVisual(cell);
        RefreshUi();
        PlayGardenHarvestFeedback(cell);
        SetStatus($"Harvested {harvestAmount} {cropName}.");
    }

    private void RefreshPlotTime()
    {
        if (plotCells == null)
        {
            return;
        }

        List<GardenPlotSaveData> savedPlots = GardenPlayerProgress.LoadPlotsAndAdvanceTime(
            waterLossPercentPerRealDay,
            DateTime.UtcNow);
        ApplyPlotStates(savedPlots);

        foreach (KeyValuePair<Vector2Int, GardenPlotSaveData> plotPair in plotStates)
        {
            Vector2Int coordinate = plotPair.Key;

            if (IsInGrid(coordinate))
            {
                RefreshCellVisual(plotCells[coordinate.x, coordinate.y]);
            }
        }

        RefreshUi();
        RefreshSelectedPlotStatus();
    }

    private void ApplyPlotStates(List<GardenPlotSaveData> savedPlots)
    {
        plotStates.Clear();

        foreach (GardenPlotSaveData savedPlot in savedPlots)
        {
            if (savedPlot == null ||
                (!savedPlot.isPlowed && string.IsNullOrWhiteSpace(savedPlot.cropId)))
            {
                continue;
            }

            plotStates[new Vector2Int(savedPlot.x, savedPlot.z)] = savedPlot;
        }
    }

    private void PersistPlotStates()
    {
        List<GardenPlotSaveData> statesToSave = new List<GardenPlotSaveData>(plotStates.Count);

        foreach (GardenPlotSaveData state in plotStates.Values)
        {
            if (state != null && (state.isPlowed || !string.IsNullOrWhiteSpace(state.cropId)))
            {
                statesToSave.Add(state);
            }
        }

        GardenPlayerProgress.SavePlots(statesToSave, DateTime.UtcNow);
    }

    private GardenPlotSaveData GetOrCreatePlotState(Vector2Int coordinate)
    {
        if (plotStates.TryGetValue(coordinate, out GardenPlotSaveData state))
        {
            return state;
        }

        state = new GardenPlotSaveData
        {
            x = coordinate.x,
            z = coordinate.y,
            isPlowed = false,
            cropId = string.Empty,
            waterPercent = 0f,
            remainingGrowthSeconds = 0f
        };
        plotStates.Add(coordinate, state);
        return state;
    }

    private void RefreshCellVisual(GardenPlotCell cell)
    {
        if (cell == null)
        {
            return;
        }

        GardenPlotSaveData state = GetExistingPlotState(cell.Coordinate);
        bool isPlowed = state != null && state.isPlowed;

        if (cell.IsPlowedVisual != isPlowed || cell.GroundVisual == null)
        {
            GameObject groundVisual = CreateGroundVisual(cell.transform, isPlowed);
            cell.SetGroundVisual(groundVisual, isPlowed);
        }

        if (state == null || string.IsNullOrWhiteSpace(state.cropId))
        {
            cell.ClearPlantVisual();
            RefreshCellHighlight(cell);
            return;
        }

        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, state.cropId);

        if (crop == null)
        {
            cell.ClearPlantVisual();
            RefreshCellHighlight(cell);
            return;
        }

        if (!cell.HasPlantVisualFor(crop.CropId))
        {
            CreatePlantVisual(cell, crop);
        }

        cell.SetWaterPercent(state.waterPercent);
        float growthProgress = crop.GrowthDurationSeconds <= 0f
            ? 1f
            : 1f - Mathf.Clamp01(state.remainingGrowthSeconds / crop.GrowthDurationSeconds);
        cell.SetGrowthProgress(growthProgress, minimumPlantScale);
        cell.SetCropStatus(
            GetCropStatusLabel(crop, state),
            gardenCamera,
            cropStatusLabelHeight);
        RefreshCellHighlight(cell);
    }

    private string GetCropStatusLabel(GardenCropDefinition crop, GardenPlotSaveData state)
    {
        if (state.remainingGrowthSeconds <= 0f)
        {
            return $"{crop.DisplayName}\nReady";
        }

        if (state.waterPercent <= 0f)
        {
            return $"{crop.DisplayName}\nNeeds Water";
        }

        return $"{crop.DisplayName}\n{FormatDuration(state.remainingGrowthSeconds)}";
    }

    private GameObject CreateGroundVisual(Transform parent, bool isPlowed)
    {
        GameObject prefab = isPlowed ? plowedGroundCubePrefab : earthCubePrefab;
        GameObject visual;

        if (prefab != null)
        {
            visual = Instantiate(prefab, parent);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
        }
        else
        {
            visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = isPlowed ? "Plowed Ground Placeholder" : "Earth Ground Placeholder";
            visual.transform.SetParent(parent, false);
            visual.transform.localPosition = Vector3.down * (fallbackCubeHeight * 0.5f);
            visual.transform.localScale = new Vector3(cellSize, fallbackCubeHeight, cellSize);

            Renderer renderer = visual.GetComponent<Renderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = isPlowed
                    ? fallbackPlowedEarthMaterial
                    : fallbackEarthMaterial;
            }
        }

        if (visual.GetComponentInChildren<Collider>() == null)
        {
            visual.AddComponent<BoxCollider>();
        }

        return visual;
    }

    private void CreatePlantVisual(GardenPlotCell cell, GardenCropDefinition crop)
    {
        GameObject plantVisual;

        if (crop.PlantPrefab != null)
        {
            plantVisual = Instantiate(crop.PlantPrefab, cell.transform);
            plantVisual.transform.position = cell.GetGroundSurfacePosition() + Vector3.up * 0.05f;
            plantVisual.transform.localRotation = Quaternion.identity;
        }
        else
        {
            plantVisual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            plantVisual.name = $"{crop.DisplayName} Placeholder";
            plantVisual.transform.SetParent(cell.transform, false);
            plantVisual.transform.localPosition = Vector3.up * 0.7f;
            plantVisual.transform.localScale = new Vector3(0.36f, 0.65f, 0.36f);
            Destroy(plantVisual.GetComponent<Collider>());

            Renderer renderer = plantVisual.GetComponent<Renderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = GetFallbackPlantMaterial(crop);
            }
        }

        GameObject waterBar = CreateWaterBarVisual(cell.transform, out Slider waterSlider, out Transform waterFill);
        GameObject statusLabel = CreateCropStatusLabel(cell.transform, out TMP_Text statusText);
        cell.SetPlantVisual(
            crop.CropId,
            plantVisual,
            waterBar,
            waterSlider,
            waterFill,
            statusLabel,
            statusText);
    }

    private GameObject CreateCropStatusLabel(Transform parent, out TMP_Text statusText)
    {
        if (cropStatusLabelPrefab != null)
        {
            GameObject prefabStatusObject = Instantiate(cropStatusLabelPrefab, parent);
            prefabStatusObject.name = "Crop Status Label";
            prefabStatusObject.transform.localPosition = Vector3.up * cropStatusLabelHeight;
            prefabStatusObject.transform.localRotation = Quaternion.identity;
            statusText = prefabStatusObject.GetComponentInChildren<TMP_Text>(true);

            if (statusText != null)
            {
                statusText.raycastTarget = false;
                return prefabStatusObject;
            }

            Destroy(prefabStatusObject);
        }

        GameObject statusObject = new GameObject("Crop Status Label");
        statusObject.transform.SetParent(parent, false);
        statusObject.transform.localPosition = Vector3.up * cropStatusLabelHeight;
        statusText = statusObject.AddComponent<TextMeshPro>();
        statusText.font = TMP_Settings.defaultFontAsset;
        statusText.fontSize = 2.3f;
        statusText.alignment = TextAlignmentOptions.Center;
        statusText.color = Color.white;
        statusText.outlineWidth = 0.16f;
        statusText.enableWordWrapping = false;
        statusText.raycastTarget = false;
        return statusObject;
    }

    private GameObject CreateWaterBarVisual(
        Transform parent,
        out Slider waterSlider,
        out Transform waterFill)
    {
        waterSlider = null;
        waterFill = null;

        if (waterBarPrefab != null)
        {
            GameObject waterBar = Instantiate(waterBarPrefab, parent);
            waterBar.transform.localPosition = Vector3.up * 1.45f;
            waterBar.transform.localRotation = Quaternion.identity;
            waterSlider = waterBar.GetComponentInChildren<Slider>(true);
            return waterBar;
        }

        GameObject waterBarRoot = new GameObject("Water Bar Placeholder");
        waterBarRoot.transform.SetParent(parent, false);
        waterBarRoot.transform.localPosition = Vector3.up * 1.42f;

        GameObject background = GameObject.CreatePrimitive(PrimitiveType.Cube);
        background.name = "Background";
        background.transform.SetParent(waterBarRoot.transform, false);
        background.transform.localScale = new Vector3(0.72f, 0.07f, 0.09f);
        background.GetComponent<Renderer>().sharedMaterial = fallbackWaterBackgroundMaterial;
        Destroy(background.GetComponent<Collider>());

        GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fill.name = "Fill";
        fill.transform.SetParent(waterBarRoot.transform, false);
        fill.GetComponent<Renderer>().sharedMaterial = fallbackWaterFillMaterial;
        Destroy(fill.GetComponent<Collider>());
        waterFill = fill.transform;
        return waterBarRoot;
    }

    private void EnsureUi()
    {
        bool hasCompleteManualUi = plowButton != null && waterButton != null &&
            harvestButton != null && expandGardenButton != null && returnButton != null &&
            resourcesText != null && gardenSizeText != null &&
            statusText != null && shopButtonContainer != null && seedButtonContainer != null;

        if (hasCompleteManualUi)
        {
            return;
        }

        CreateFallbackUi();
    }

    private void CreateFallbackUi()
    {
        GameObject canvasObject = new GameObject(
            "Garden Runtime UI",
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler canvasScaler = canvasObject.GetComponent<CanvasScaler>();
        canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasScaler.matchWidthOrHeight = 0f;

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject eventSystemObject = new GameObject(
                "Garden EventSystem",
                typeof(EventSystem),
                typeof(StandaloneInputModule));
            eventSystemObject.transform.SetParent(canvasObject.transform, false);
        }

        RectTransform panel = CreateUiContainer(
            "Garden Controls",
            canvasObject.transform,
            new Vector2(18f, -18f),
            new Vector2(360f, 720f));
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0.04f, 0.13f, 0.10f, 0.9f);

        resourcesText = CreateUiText(
            "Resources",
            panel,
            new Vector2(16f, -16f),
            new Vector2(328f, 88f),
            23f,
            TextAlignmentOptions.TopLeft);
        gardenSizeText = CreateUiText(
            "Garden Size",
            panel,
            new Vector2(16f, -108f),
            new Vector2(328f, 46f),
            18f,
            TextAlignmentOptions.TopLeft);
        statusText = CreateUiText(
            "Status",
            panel,
            new Vector2(16f, -160f),
            new Vector2(328f, 74f),
            18f,
            TextAlignmentOptions.TopLeft);

        plowButton = CreateUiButton(
            "Plow Button",
            panel,
            "Plow",
            new Vector2(16f, -242f),
            new Vector2(100f, 38f));
        waterButton = CreateUiButton(
            "Water Button",
            panel,
            "Water",
            new Vector2(130f, -242f),
            new Vector2(100f, 38f));
        harvestButton = CreateUiButton(
            "Harvest Button",
            panel,
            "Harvest",
            new Vector2(244f, -242f),
            new Vector2(100f, 38f));
        expandGardenButton = CreateUiButton(
            "Expand Garden Button",
            panel,
            "Expand Garden",
            new Vector2(16f, -288f),
            new Vector2(328f, 38f));
        returnButton = CreateUiButton(
            "Return Button",
            panel,
            "Return",
            new Vector2(16f, -334f),
            new Vector2(328f, 38f));

        TMP_Text shopTitle = CreateUiText(
            "Shop Title",
            panel,
            new Vector2(16f, -386f),
            new Vector2(328f, 26f),
            20f,
            TextAlignmentOptions.Left);
        shopTitle.text = "Seed Shop";
        shopButtonContainer = CreateUiContainer(
            "Shop Buttons",
            panel,
            new Vector2(16f, -414f),
            new Vector2(328f, 116f));

        TMP_Text seedTitle = CreateUiText(
            "Seeds Title",
            panel,
            new Vector2(16f, -542f),
            new Vector2(328f, 26f),
            20f,
            TextAlignmentOptions.Left);
        seedTitle.text = "Seeds";
        seedButtonContainer = CreateUiContainer(
            "Seed Buttons",
            panel,
            new Vector2(16f, -570f),
            new Vector2(328f, 116f));
    }

    private void BindUi()
    {
        plowButton.onClick.AddListener(SelectPlow);
        waterButton.onClick.AddListener(SelectWater);
        harvestButton.onClick.AddListener(SelectHarvest);
        expandGardenButton.onClick.AddListener(ExpandGarden);
        returnButton.onClick.AddListener(ReturnToMainMenu);
    }

    private void RebuildDynamicUi()
    {
        foreach (GameObject generatedObject in generatedUiObjects)
        {
            if (generatedObject != null)
            {
                Button generatedButton = generatedObject.GetComponent<Button>();

                if (generatedButton != null)
                {
                    selectionButtonOutlines.Remove(generatedButton);
                }

                Destroy(generatedObject);
            }
        }

        generatedUiObjects.Clear();
        seedButtonsByCropId.Clear();

        int index = 0;

        foreach (GardenCropDefinition crop in Crops)
        {
            if (crop == null || !crop.HasValidId)
            {
                continue;
            }

            Button button = CreateDynamicButton(
                shopButtonContainer,
                shopButtonPrefab,
                $"Buy {crop.DisplayName} ({crop.SeedCost})",
                index);
            string cropId = crop.CropId;
            button.onClick.AddListener(() => BuySeed(cropId));
            index++;
        }

        index = 0;

        foreach (GardenCropDefinition crop in Crops)
        {
            if (crop == null || !crop.HasValidId)
            {
                continue;
            }

            int seedCount = GardenPlayerProgress.GetSeedCount(crop.CropId);
            Button button = CreateDynamicButton(
                seedButtonContainer,
                seedButtonPrefab,
                $"Plant {crop.DisplayName} ({seedCount})",
                index);
            string cropId = crop.CropId;
            button.onClick.AddListener(() => SelectSeed(cropId));
            button.interactable = seedCount > 0;
            seedButtonsByCropId[cropId] = button;
            index++;
        }

        RefreshSelectionHighlights();
    }

    private Button CreateDynamicButton(
        Transform container,
        Button prefab,
        string label,
        int index)
    {
        Button button;

        if (prefab != null)
        {
            button = Instantiate(prefab, container);
        }
        else
        {
            button = CreateUiButton(
                "Generated Crop Button",
                container,
                label,
                new Vector2(0f, -index * 38f),
                new Vector2(328f, 32f));
        }

        TMP_Text buttonText = button.GetComponentInChildren<TMP_Text>(true);

        if (buttonText != null)
        {
            buttonText.text = label;
        }

        RectTransform buttonRect = button.transform as RectTransform;

        if (buttonRect != null && container.GetComponent<LayoutGroup>() == null)
        {
            buttonRect.anchorMin = new Vector2(0f, 1f);
            buttonRect.anchorMax = new Vector2(0f, 1f);
            buttonRect.pivot = new Vector2(0f, 1f);
            buttonRect.anchoredPosition = new Vector2(0f, -index * 38f);
            buttonRect.sizeDelta = new Vector2(328f, 32f);
        }

        generatedUiObjects.Add(button.gameObject);
        return button;
    }

    private void RefreshUi()
    {
        LocalPlayerProgressSnapshot inventory = LocalPlayerProgress.GetSnapshot();
        IReadOnlyList<string> preparedCrops = GardenPlayerProgress.GetPreparedCropIds();
        string preparedText = preparedCrops.Count == 0
            ? "None"
            : string.Join(", ", preparedCrops);

        if (resourcesText != null)
        {
            resourcesText.text =
                $"Crystals: {inventory.Crystals}\nWater: {inventory.Water}\nPrepared: {preparedText}";
        }

        bool isFullyExpanded = currentGardenSize >= maximumGardenSize;

        if (gardenSizeText != null)
        {
            gardenSizeText.text = isFullyExpanded
                ? $"Garden: {currentGardenSize} x {currentGardenSize} (Fully Expanded)"
                : $"Garden: {currentGardenSize} x {currentGardenSize}\nNext expansion: {GetNextExpansionCrystalCost()} Crystals";
        }

        if (expandGardenButton != null)
        {
            expandGardenButton.interactable = !isFullyExpanded;
            TMP_Text buttonText = expandGardenButton.GetComponentInChildren<TMP_Text>(true);

            if (buttonText != null)
            {
                buttonText.text = isFullyExpanded
                    ? "Garden Fully Expanded"
                    : $"Expand to {Mathf.Min(maximumGardenSize, currentGardenSize + expansionSizeStep)} x {Mathf.Min(maximumGardenSize, currentGardenSize + expansionSizeStep)} ({GetNextExpansionCrystalCost()} Crystals)";
            }
        }
    }

    private void RefreshSelectionHighlights()
    {
        SetButtonSelectionHighlight(
            plowButton,
            interactionMode == GardenInteractionMode.Plow);
        SetButtonSelectionHighlight(
            waterButton,
            interactionMode == GardenInteractionMode.Water);
        SetButtonSelectionHighlight(
            harvestButton,
            interactionMode == GardenInteractionMode.Harvest);

        foreach (KeyValuePair<string, Button> seedButtonPair in seedButtonsByCropId)
        {
            bool isSelectedSeed = interactionMode == GardenInteractionMode.Plant &&
                string.Equals(seedButtonPair.Key, selectedCropId, StringComparison.OrdinalIgnoreCase);
            SetButtonSelectionHighlight(seedButtonPair.Value, isSelectedSeed);
        }
    }

    private void SetButtonSelectionHighlight(Button button, bool isSelected)
    {
        if (button == null)
        {
            return;
        }

        if (!selectionButtonOutlines.TryGetValue(button, out Outline outline) || outline == null)
        {
            Graphic targetGraphic = button.targetGraphic;

            if (targetGraphic == null)
            {
                targetGraphic = button.GetComponent<Graphic>();
            }

            if (targetGraphic == null)
            {
                targetGraphic = button.GetComponentInChildren<Graphic>(true);
            }

            if (targetGraphic == null)
            {
                return;
            }

            outline = targetGraphic.gameObject.AddComponent<Outline>();
            outline.effectColor = SelectedButtonOutlineColor;
            outline.effectDistance = SelectedButtonOutlineDistance;
            outline.useGraphicAlpha = false;
            selectionButtonOutlines[button] = outline;
        }

        outline.enabled = isSelected;
    }

    private void RefreshSelectedPlotStatus()
    {
        if (!selectedPlotCoordinate.HasValue)
        {
            return;
        }

        GardenPlotSaveData state = GetExistingPlotState(selectedPlotCoordinate.Value);

        if (state == null || !state.isPlowed)
        {
            SetStatus("Unplowed earth. Select Plow to prepare this plot.");
            return;
        }

        if (string.IsNullOrWhiteSpace(state.cropId))
        {
            SetStatus("Plowed and ready for a seed.");
            return;
        }

        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(cropCatalog, state.cropId);
        string cropName = crop != null ? crop.DisplayName : state.cropId;
        string growthText = state.remainingGrowthSeconds <= 0f
            ? "ready to harvest"
            : $"{FormatDuration(state.remainingGrowthSeconds)} remaining";
        string waterText = state.waterPercent <= 0f && state.remainingGrowthSeconds > 0f
            ? "water empty; timer paused"
            : $"water {state.waterPercent:0}%";
        SetStatus($"{cropName}: {growthText}; {waterText}.");
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    private Vector3 GetPlotWorldPosition(Vector2Int coordinate)
    {
        float xOffset = (gridWidth - 1) * cellSize * 0.5f;
        float zOffset = (gridDepth - 1) * cellSize * 0.5f;
        return new Vector3(
            coordinate.x * cellSize - xOffset,
            0f,
            coordinate.y * cellSize - zOffset);
    }

    private GardenPlotSaveData GetExistingPlotState(Vector2Int coordinate)
    {
        plotStates.TryGetValue(coordinate, out GardenPlotSaveData state);
        return state;
    }

    private GardenPlotCell GetPlotCell(Vector2Int coordinate)
    {
        return plotCells != null && IsInGrid(coordinate)
            ? plotCells[coordinate.x, coordinate.y]
            : null;
    }

    private void RefreshCellHighlight(GardenPlotCell cell)
    {
        if (cell == null)
        {
            return;
        }

        bool isFocused = selectedPlotCoordinate.HasValue &&
            selectedPlotCoordinate.Value == cell.Coordinate;
        cell.SetHighlightState(
            ReferenceEquals(cell, hoveredPlotCell),
            isFocused,
            fallbackHoverHighlightMaterial,
            fallbackFocusedHighlightMaterial,
            cellSize);
    }

    private bool IsInGrid(Vector2Int coordinate)
    {
        return coordinate.x >= 0 && coordinate.x < gridWidth &&
            coordinate.y >= 0 && coordinate.y < gridDepth;
    }

    private int GetNextExpansionCrystalCost()
    {
        double scaledCost = firstExpansionCrystalCost * Math.Pow(
            expansionCostMultiplier,
            currentExpansionLevel);
        return Mathf.Max(0, (int)Math.Ceiling(scaledCost));
    }

    private Material GetFallbackPlantMaterial(GardenCropDefinition crop)
    {
        if (fallbackPlantMaterials.TryGetValue(crop.CropId, out Material material))
        {
            return material;
        }

        material = CreateMaterial(crop.PlaceholderColor);
        fallbackPlantMaterials.Add(crop.CropId, material);
        return material;
    }

    private static Material CreateMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");

        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        Material material = new Material(shader);
        material.color = color;
        return material;
    }

    private static void DestroyMaterial(Material material)
    {
        if (material != null)
        {
            Destroy(material);
        }
    }

    private static RectTransform CreateUiContainer(
        string objectName,
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        GameObject containerObject = new GameObject(objectName, typeof(RectTransform));
        RectTransform rectTransform = containerObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;
        return rectTransform;
    }

    private static TMP_Text CreateUiText(
        string objectName,
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size,
        float fontSize,
        TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rectTransform = textObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateUiButton(
        string objectName,
        Transform parent,
        string label,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        GameObject buttonObject = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(Image),
            typeof(Button));
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.SetParent(parent, false);
        buttonRect.anchorMin = new Vector2(0f, 1f);
        buttonRect.anchorMax = new Vector2(0f, 1f);
        buttonRect.pivot = new Vector2(0f, 1f);
        buttonRect.anchoredPosition = anchoredPosition;
        buttonRect.sizeDelta = size;

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.45f, 0.24f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;

        TMP_Text buttonText = CreateUiText(
            "Label",
            buttonObject.transform,
            Vector2.zero,
            Vector2.zero,
            17f,
            TextAlignmentOptions.Center);
        RectTransform textRect = buttonText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        buttonText.text = label;
        return button;
    }

    private static string FormatDuration(float totalSeconds)
    {
        TimeSpan duration = TimeSpan.FromSeconds(Mathf.Max(0f, totalSeconds));

        if (duration.TotalHours >= 1d)
        {
            return $"{(int)duration.TotalHours}h {duration.Minutes}m";
        }

        if (duration.TotalMinutes >= 1d)
        {
            return $"{Mathf.CeilToInt((float)duration.TotalMinutes)}m";
        }

        return $"{Mathf.Max(1, Mathf.CeilToInt((float)duration.TotalSeconds))}s";
    }
}

[DisallowMultipleComponent]
public sealed class GardenPlotCell : MonoBehaviour
{
    public Vector2Int Coordinate { get; private set; }
    public GameObject GroundVisual { get; private set; }
    public bool IsPlowedVisual { get; private set; }

    private float groundSurfaceHeight;
    private string plantedCropId;
    private GameObject plantVisual;
    private GameObject waterBarVisual;
    private Slider waterSlider;
    private Transform fallbackWaterFill;
    private GameObject cropStatusVisual;
    private TMP_Text cropStatusText;
    private Camera billboardCamera;
    private Vector3 plantBaseScale;
    private GameObject hoverHighlightVisual;
    private GameObject focusedHighlightVisual;

    public void Initialize(Vector2Int coordinate)
    {
        Coordinate = coordinate;
    }

    public Vector3 GetGroundSurfacePosition()
    {
        return transform.TransformPoint(Vector3.up * groundSurfaceHeight);
    }

    public void SetGroundVisual(GameObject visual, bool isPlowed)
    {
        if (GroundVisual != null)
        {
            Destroy(GroundVisual);
        }

        GroundVisual = visual;
        IsPlowedVisual = isPlowed;
        groundSurfaceHeight = GetGroundSurfaceHeight(visual);
        UpdateHighlightSurfaceHeight();
    }

    public bool HasPlantVisualFor(string cropId)
    {
        return plantVisual != null && string.Equals(plantedCropId, cropId, StringComparison.OrdinalIgnoreCase);
    }

    public void SetPlantVisual(
        string cropId,
        GameObject newPlantVisual,
        GameObject newWaterBarVisual,
        Slider newWaterSlider,
        Transform newFallbackWaterFill,
        GameObject newCropStatusVisual,
        TMP_Text newCropStatusText)
    {
        ClearPlantVisual();
        plantedCropId = cropId;
        plantVisual = newPlantVisual;
        waterBarVisual = newWaterBarVisual;
        waterSlider = newWaterSlider;
        fallbackWaterFill = newFallbackWaterFill;
        cropStatusVisual = newCropStatusVisual;
        cropStatusText = newCropStatusText;
        plantBaseScale = newPlantVisual != null ? newPlantVisual.transform.localScale : Vector3.one;
    }

    public void SetWaterPercent(float waterPercent)
    {
        float normalizedWater = Mathf.Clamp01(waterPercent / 100f);

        if (waterSlider != null)
        {
            waterSlider.value = normalizedWater;
        }

        if (fallbackWaterFill != null)
        {
            const float barWidth = 0.66f;
            fallbackWaterFill.localScale = new Vector3(
                barWidth * normalizedWater,
                0.09f,
                0.10f);
            fallbackWaterFill.localPosition = new Vector3(
                -barWidth * 0.5f + (barWidth * normalizedWater * 0.5f),
                0f,
                0f);
        }
    }

    public void SetGrowthProgress(float growthProgress, float minimumScale)
    {
        if (plantVisual == null)
        {
            return;
        }

        float scale = Mathf.Lerp(
            Mathf.Clamp(minimumScale, 0.05f, 1f),
            1f,
            Mathf.Clamp01(growthProgress));
        plantVisual.transform.localScale = plantBaseScale * scale;
    }

    public void SetCropStatus(string status, Camera camera, float labelHeight)
    {
        billboardCamera = camera;

        if (cropStatusVisual != null)
        {
            cropStatusVisual.transform.localPosition = Vector3.up * Mathf.Max(0.1f, labelHeight);
        }

        if (cropStatusText != null)
        {
            cropStatusText.text = status;
        }

        UpdateBillboardRotation();
    }

    private void LateUpdate()
    {
        UpdateBillboardRotation();
    }

    private void UpdateBillboardRotation()
    {
        if (billboardCamera == null)
        {
            return;
        }

        Quaternion billboardRotation = billboardCamera.transform.rotation;

        if (cropStatusVisual != null)
        {
            cropStatusVisual.transform.rotation = billboardRotation;
        }

        if (waterBarVisual != null)
        {
            waterBarVisual.transform.rotation = billboardRotation;
        }
    }

    public void SetHighlightState(
        bool isHovered,
        bool isFocused,
        Material hoverMaterial,
        Material focusedMaterial,
        float cellSize)
    {
        bool shouldShowHover = isHovered && !isFocused;

        if (shouldShowHover && hoverHighlightVisual == null)
        {
            hoverHighlightVisual = CreateHighlightVisual(
                "Hover Highlight",
                hoverMaterial,
                cellSize);
        }

        if (isFocused && focusedHighlightVisual == null)
        {
            focusedHighlightVisual = CreateHighlightVisual(
                "Focused Highlight",
                focusedMaterial,
                cellSize);
        }

        if (focusedHighlightVisual != null)
        {
            focusedHighlightVisual.SetActive(isFocused);
        }

        if (hoverHighlightVisual != null)
        {
            hoverHighlightVisual.SetActive(shouldShowHover);
        }
    }

    public void ClearPlantVisual()
    {
        if (plantVisual != null)
        {
            Destroy(plantVisual);
        }

        if (waterBarVisual != null)
        {
            Destroy(waterBarVisual);
        }

        if (cropStatusVisual != null)
        {
            Destroy(cropStatusVisual);
        }

        plantedCropId = null;
        plantVisual = null;
        waterBarVisual = null;
        waterSlider = null;
        fallbackWaterFill = null;
        cropStatusVisual = null;
        cropStatusText = null;
        billboardCamera = null;
        plantBaseScale = Vector3.one;
    }

    private GameObject CreateHighlightVisual(string objectName, Material material, float cellSize)
    {
        GameObject root = new GameObject(objectName);
        root.transform.SetParent(transform, false);
        root.transform.localPosition = Vector3.up * groundSurfaceHeight;
        float size = Mathf.Max(0.1f, cellSize);
        float thickness = Mathf.Clamp(size * 0.06f, 0.025f, 0.08f);
        float edgeOffset = size * 0.5f - thickness * 0.5f;
        float heightOffset = thickness * 0.5f + 0.01f;

        CreateHighlightEdge(root.transform, new Vector3(0f, heightOffset, edgeOffset),
            new Vector3(size, 0.05f, thickness), material);
        CreateHighlightEdge(root.transform, new Vector3(0f, heightOffset, -edgeOffset),
            new Vector3(size, 0.05f, thickness), material);
        CreateHighlightEdge(root.transform, new Vector3(edgeOffset, heightOffset, 0f),
            new Vector3(thickness, 0.05f, size), material);
        CreateHighlightEdge(root.transform, new Vector3(-edgeOffset, heightOffset, 0f),
            new Vector3(thickness, 0.05f, size), material);
        root.SetActive(false);
        return root;
    }

    private float GetGroundSurfaceHeight(GameObject visual)
    {
        if (visual == null)
        {
            return 0f;
        }

        float highestWorldY = float.NegativeInfinity;
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);

        foreach (Renderer renderer in renderers)
        {
            highestWorldY = Mathf.Max(highestWorldY, renderer.bounds.max.y);
        }

        if (float.IsNegativeInfinity(highestWorldY))
        {
            Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);

            foreach (Collider collider in colliders)
            {
                highestWorldY = Mathf.Max(highestWorldY, collider.bounds.max.y);
            }
        }

        if (float.IsNegativeInfinity(highestWorldY))
        {
            return 0f;
        }

        Vector3 surfacePoint = transform.position +
            Vector3.up * (highestWorldY - transform.position.y);
        return Mathf.Max(0f, transform.InverseTransformPoint(surfacePoint).y);
    }

    private void UpdateHighlightSurfaceHeight()
    {
        Vector3 highlightPosition = Vector3.up * groundSurfaceHeight;

        if (hoverHighlightVisual != null)
        {
            hoverHighlightVisual.transform.localPosition = highlightPosition;
        }

        if (focusedHighlightVisual != null)
        {
            focusedHighlightVisual.transform.localPosition = highlightPosition;
        }
    }

    private static void CreateHighlightEdge(
        Transform parent,
        Vector3 localPosition,
        Vector3 localScale,
        Material material)
    {
        GameObject edge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        edge.transform.SetParent(parent, false);
        edge.transform.localPosition = localPosition;
        edge.transform.localScale = localScale;
        Renderer renderer = edge.GetComponent<Renderer>();

        if (renderer != null)
        {
            renderer.sharedMaterial = material;
        }

        Destroy(edge.GetComponent<Collider>());
    }
}

public static class GardenSceneBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoadCallback()
    {
        SceneManager.sceneLoaded -= BootstrapGardenScene;
        SceneManager.sceneLoaded += BootstrapGardenScene;
    }

    private static void BootstrapGardenScene(Scene activeScene, LoadSceneMode loadSceneMode)
    {
        if (!activeScene.isLoaded || activeScene.name != "Garden" ||
            UnityEngine.Object.FindFirstObjectByType<GardenGameManager>() != null)
        {
            return;
        }

        GameObject managerObject = new GameObject("Garden Manager");
        managerObject.AddComponent<GardenGameManager>();
    }
}
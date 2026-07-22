using UnityEngine;

[DisallowMultipleComponent]
public sealed class GardenSessionBuffController : MonoBehaviour
{
    public float MovementSpeedMultiplier { get; private set; } = 1f;
    public float DigRangeMultiplier { get; private set; } = 1f;
    public float HealthRegenerationPercent { get; private set; }
    public float HealthRegenerationIntervalSeconds { get; private set; }

    private PlayerStats playerStats;
    private NetworkPlayerController playerController;
    private VoxelInteractor voxelInteractor;
    private float nextHealthRegenerationTime;
    private bool isInitialized;

    public void InitializeForSession(PlayerStats localPlayerStats)
    {
        if (isInitialized || localPlayerStats == null)
        {
            return;
        }

        playerStats = localPlayerStats;
        playerController = GetComponent<NetworkPlayerController>();
        voxelInteractor = GetComponent<VoxelInteractor>();
        ResetEffects();

        foreach (string cropId in GardenPlayerProgress.TakePreparedCropsForSession())
        {
            GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(null, cropId);

            if (crop == null)
            {
                continue;
            }

            foreach (GardenSessionEffectDefinition effect in crop.SessionEffects)
            {
                if (effect != null)
                {
                    effect.Apply(this);
                }
            }
        }

        ApplyControllerModifiers();
        nextHealthRegenerationTime = Time.unscaledTime + HealthRegenerationIntervalSeconds;
        isInitialized = true;
    }

    public void ResetEffects()
    {
        MovementSpeedMultiplier = 1f;
        DigRangeMultiplier = 1f;
        HealthRegenerationPercent = 0f;
        HealthRegenerationIntervalSeconds = 0f;
        ApplyControllerModifiers();
    }

    public void ApplyMovementSpeedMultiplier(float multiplier)
    {
        MovementSpeedMultiplier *= Mathf.Max(0f, multiplier);
        ApplyControllerModifiers();
    }

    public void ApplyDigRangeMultiplier(float multiplier)
    {
        DigRangeMultiplier *= Mathf.Max(0f, multiplier);
        ApplyControllerModifiers();
    }

    public void ApplyHealthRegeneration(float maximumHealthPercentPerTick, float tickIntervalSeconds)
    {
        HealthRegenerationPercent = Mathf.Max(
            HealthRegenerationPercent,
            Mathf.Clamp01(maximumHealthPercentPerTick));
        HealthRegenerationIntervalSeconds = HealthRegenerationIntervalSeconds <= 0f
            ? Mathf.Max(0.1f, tickIntervalSeconds)
            : Mathf.Min(HealthRegenerationIntervalSeconds, Mathf.Max(0.1f, tickIntervalSeconds));
    }

    private void Update()
    {
        if (!isInitialized || playerStats == null || HealthRegenerationPercent <= 0f ||
            HealthRegenerationIntervalSeconds <= 0f || !playerStats.IsAlive ||
            playerStats.Health >= PlayerStats.StartingHealth ||
            Time.unscaledTime < nextHealthRegenerationTime)
        {
            return;
        }

        int healthToRestore = Mathf.Max(
            1,
            Mathf.RoundToInt(PlayerStats.StartingHealth * HealthRegenerationPercent));
        playerStats.RequestGardenHealthRegeneration(
            healthToRestore,
            HealthRegenerationIntervalSeconds);
        nextHealthRegenerationTime = Time.unscaledTime + HealthRegenerationIntervalSeconds;
    }

    private void ApplyControllerModifiers()
    {
        if (playerController != null)
        {
            playerController.SetGardenMovementSpeedMultiplier(MovementSpeedMultiplier);
        }

        if (voxelInteractor != null)
        {
            voxelInteractor.SetGardenTargetDistanceMultiplier(DigRangeMultiplier);
        }
    }
}
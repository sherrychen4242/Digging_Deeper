using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenCropCatalog",
    menuName = "Digging Deeper/Garden/Crop Catalog")]
public sealed class GardenCropCatalog : ScriptableObject
{
    [SerializeField] private GardenCropDefinition[] crops;

    public IReadOnlyList<GardenCropDefinition> Crops => crops ?? Array.Empty<GardenCropDefinition>();

    private void OnEnable()
    {
        GardenCropCatalogResolver.RegisterCatalog(this);
    }

    public GardenCropDefinition FindCrop(string cropId)
    {
        return GardenCropCatalogResolver.FindCrop(this, cropId);
    }
}

[CreateAssetMenu(
    fileName = "GardenCrop",
    menuName = "Digging Deeper/Garden/Crop")]
public sealed class GardenCropDefinition : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string cropId = "new-crop";
    [SerializeField] private string displayName = "New Crop";

    [Header("Shop And Growth")]
    [SerializeField, Min(0)] private int seedCost = 10;
    [SerializeField, Min(0.01f)] private float growthDurationHours = 1f;
    [SerializeField, Min(1)] private int harvestAmount = 1;

    [Header("Visual")]
    [SerializeField] private GameObject plantPrefab;
    [SerializeField] private Color placeholderColor = Color.green;

    [Header("Game Session Effects")]
    [SerializeField] private GardenSessionEffectDefinition[] sessionEffects;

    public string CropId => cropId;
    public string DisplayName => displayName;
    public int SeedCost => seedCost;
    public float GrowthDurationSeconds => growthDurationHours * 60f * 60f;
    public int HarvestAmount => harvestAmount;
    public GameObject PlantPrefab => plantPrefab;
    public Color PlaceholderColor => placeholderColor;
    public IReadOnlyList<GardenSessionEffectDefinition> SessionEffects =>
        sessionEffects ?? Array.Empty<GardenSessionEffectDefinition>();

    public bool HasValidId => !string.IsNullOrWhiteSpace(cropId);

    public static GardenCropDefinition CreateRuntimeFallback(
        string id,
        string name,
        int cost,
        float growthHours,
        Color placeholderColor,
        params GardenSessionEffectDefinition[] effects)
    {
        GardenCropDefinition crop = CreateInstance<GardenCropDefinition>();
        crop.hideFlags = HideFlags.DontSave;
        crop.cropId = id;
        crop.displayName = name;
        crop.seedCost = cost;
        crop.growthDurationHours = growthHours;
        crop.harvestAmount = 1;
        crop.sessionEffects = effects;
        crop.placeholderColor = placeholderColor;
        return crop;
    }
}

public static class GardenCropCatalogResolver
{
    private static GardenCropDefinition[] fallbackCrops;
    private static GardenCropCatalog activeCatalog;

    public static void RegisterCatalog(GardenCropCatalog catalog)
    {
        if (catalog != null && catalog.Crops.Count > 0)
        {
            activeCatalog = catalog;
        }
    }

    public static IReadOnlyList<GardenCropDefinition> GetCrops(GardenCropCatalog catalog)
    {
        GardenCropCatalog resolvedCatalog = catalog != null ? catalog : activeCatalog;

        if (resolvedCatalog != null && resolvedCatalog.Crops.Count > 0)
        {
            return resolvedCatalog.Crops;
        }

        EnsureFallbackCrops();
        return fallbackCrops;
    }

    public static GardenCropDefinition FindCrop(GardenCropCatalog catalog, string cropId)
    {
        if (string.IsNullOrWhiteSpace(cropId))
        {
            return null;
        }

        IReadOnlyList<GardenCropDefinition> crops = GetCrops(catalog);

        foreach (GardenCropDefinition crop in crops)
        {
            if (crop != null && string.Equals(crop.CropId, cropId, StringComparison.OrdinalIgnoreCase))
            {
                return crop;
            }
        }

        return null;
    }

    private static void EnsureFallbackCrops()
    {
        if (fallbackCrops != null)
        {
            return;
        }

        fallbackCrops = new[]
        {
            GardenCropDefinition.CreateRuntimeFallback(
                "carrot",
                "Carrot",
                10,
                0.01f,
                new Color(1f, 0.36f, 0.05f),
                GardenMovementSpeedEffect.CreateRuntime(1.2f)),
            GardenCropDefinition.CreateRuntimeFallback(
                "corn",
                "Corn",
                25,
                0.02f,
                new Color(1f, 0.82f, 0.12f),
                GardenDigRangeEffect.CreateRuntime(1.5f)),
            GardenCropDefinition.CreateRuntimeFallback(
                "lettuce",
                "Lettuce",
                15,
                0.01f,
                new Color(0.23f, 0.78f, 0.28f),
                GardenHealthRegenerationEffect.CreateRuntime(0.01f, 10f))
        };
    }
}
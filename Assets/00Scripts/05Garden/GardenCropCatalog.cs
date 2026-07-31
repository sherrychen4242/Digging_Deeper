using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenCropCatalog",
    menuName = "Digging Deeper/Garden/Crop Catalog")]
public sealed class GardenCropCatalog : ScriptableObject
{
    [SerializeField] private GardenCropDefinition[] crops;

    public IReadOnlyList<GardenCropDefinition> Crops =>
        crops ?? Array.Empty<GardenCropDefinition>();

    private void OnEnable()
    {
        GardenCropCatalogResolver.RegisterCatalog(this);
    }

    public GardenCropDefinition FindCrop(string cropId)
    {
        return GardenCropCatalogResolver.FindCrop(this, cropId);
    }
}
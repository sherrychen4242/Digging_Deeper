using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class GardenItemStack
{
    public string itemId;
    public int amount;

    public GardenItemStack()
    {
    }

    public GardenItemStack(string itemId, int amount)
    {
        this.itemId = itemId;
        this.amount = amount;
    }
}

[Serializable]
public sealed class GardenPlotSaveData
{
    public int x;
    public int z;
    public bool isPlowed;
    public string cropId;
    public float waterPercent;
    public float remainingGrowthSeconds;

    public GardenPlotSaveData Clone()
    {
        return new GardenPlotSaveData
        {
            x = x,
            z = z,
            isPlowed = isPlowed,
            cropId = cropId,
            waterPercent = waterPercent,
            remainingGrowthSeconds = remainingGrowthSeconds
        };
    }
}

[Serializable]
public sealed class GardenSaveData
{
    public long lastUpdatedUtcTicks;
    public int unlockedGardenSize;
    public int gardenExpansionLevel;
    public List<GardenItemStack> seeds = new List<GardenItemStack>();
    public List<GardenItemStack> harvestedCrops = new List<GardenItemStack>();
    public List<string> preparedCropIds = new List<string>();
    public List<GardenPlotSaveData> plots = new List<GardenPlotSaveData>();

    public void EnsureCollections()
    {
        unlockedGardenSize = Mathf.Max(0, unlockedGardenSize);
        gardenExpansionLevel = Mathf.Max(0, gardenExpansionLevel);

        if (seeds == null)
        {
            seeds = new List<GardenItemStack>();
        }

        if (harvestedCrops == null)
        {
            harvestedCrops = new List<GardenItemStack>();
        }

        if (preparedCropIds == null)
        {
            preparedCropIds = new List<string>();
        }

        if (plots == null)
        {
            plots = new List<GardenPlotSaveData>();
        }
    }
}

public static class GardenPlayerProgress
{
    private const string SaveKey = "DiggingDeeper.Garden.Progress.v1";
    private const float SecondsPerRealDay = 24f * 60f * 60f;

    public static void Reset()
    {
        PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();
    }

    public static int GetSeedCount(string cropId)
    {
        return GetStackAmount(LoadData().seeds, cropId);
    }

    public static int GetHarvestedCropCount(string cropId)
    {
        return GetStackAmount(LoadData().harvestedCrops, cropId);
    }

    public static IReadOnlyList<string> GetPreparedCropIds()
    {
        GardenSaveData data = LoadData();
        return data.preparedCropIds.ToArray();
    }

    public static int GetUnlockedGardenSize(int startingGardenSize, int maximumGardenSize)
    {
        int minimumSize = Mathf.Max(1, startingGardenSize);
        int maximumSize = Mathf.Max(minimumSize, maximumGardenSize);
        GardenSaveData data = LoadData();
        int unlockedSize = data.unlockedGardenSize <= 0
            ? minimumSize
            : Mathf.Clamp(data.unlockedGardenSize, minimumSize, maximumSize);

        if (data.unlockedGardenSize != unlockedSize)
        {
            data.unlockedGardenSize = unlockedSize;
            SaveData(data);
        }

        return unlockedSize;
    }

    public static int GetGardenExpansionLevel()
    {
        return LoadData().gardenExpansionLevel;
    }

    public static bool TryUnlockGardenExpansion(
        int nextGardenSize,
        int nextExpansionLevel,
        int crystalCost,
        out string message)
    {
        if (nextGardenSize <= 0 || nextExpansionLevel < 0 || crystalCost < 0)
        {
            message = "The requested garden expansion is invalid.";
            return false;
        }

        LocalPlayerProgressSnapshot inventory = LocalPlayerProgress.GetSnapshot();

        if (inventory.Crystals < crystalCost)
        {
            message = $"You need {crystalCost} crystals to expand the garden.";
            return false;
        }

        LocalPlayerProgress.SaveInventory(inventory.Crystals - crystalCost, inventory.Water);

        GardenSaveData data = LoadData();
        data.unlockedGardenSize = nextGardenSize;
        data.gardenExpansionLevel = nextExpansionLevel;
        SaveData(data);
        message = $"Garden expanded to {nextGardenSize} x {nextGardenSize}.";
        return true;
    }

    public static bool TryBuySeeds(GardenCropDefinition crop, int amount, out string message)
    {
        if (crop == null || !crop.HasValidId || amount <= 0)
        {
            message = "Choose a valid crop and quantity.";
            return false;
        }

        long totalCost = (long)crop.SeedCost * amount;
        LocalPlayerProgressSnapshot inventory = LocalPlayerProgress.GetSnapshot();

        if (totalCost > inventory.Crystals)
        {
            message = "Not enough crystals.";
            return false;
        }

        LocalPlayerProgress.SaveInventory(
            inventory.Crystals - (int)totalCost,
            inventory.Water);

        GardenSaveData data = LoadData();
        AddToStack(data.seeds, crop.CropId, amount);
        SaveData(data);
        message = $"Bought {amount} {crop.DisplayName} seed(s).";
        return true;
    }

    public static bool TryUseSeed(string cropId)
    {
        GardenSaveData data = LoadData();

        if (!TryRemoveFromStack(data.seeds, cropId, 1))
        {
            return false;
        }

        SaveData(data);
        return true;
    }

    public static void AddHarvestedCrop(string cropId, int amount)
    {
        if (string.IsNullOrWhiteSpace(cropId) || amount <= 0)
        {
            return;
        }

        GardenSaveData data = LoadData();
        AddToStack(data.harvestedCrops, cropId, amount);
        SaveData(data);
    }

    public static bool TryUseWater()
    {
        LocalPlayerProgressSnapshot inventory = LocalPlayerProgress.GetSnapshot();

        if (inventory.Water <= 0)
        {
            return false;
        }

        LocalPlayerProgress.SaveInventory(inventory.Crystals, inventory.Water - 1);
        return true;
    }

    public static bool TryPrepareCropForNextSession(string cropId)
    {
        if (string.IsNullOrWhiteSpace(cropId))
        {
            return false;
        }

        GardenSaveData data = LoadData();

        foreach (string preparedCropId in data.preparedCropIds)
        {
            if (string.Equals(preparedCropId, cropId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (!TryRemoveFromStack(data.harvestedCrops, cropId, 1))
        {
            return false;
        }

        data.preparedCropIds.Add(cropId);
        SaveData(data);
        return true;
    }

    public static bool TrySetPreparedCropsForNextSession(
        IEnumerable<string> cropIds,
        out string unavailableCropId)
    {
        GardenSaveData data = LoadData();
        List<string> requestedCropIds = new List<string>();

        if (cropIds != null)
        {
            foreach (string cropId in cropIds)
            {
                if (!string.IsNullOrWhiteSpace(cropId) &&
                    !ContainsCropId(requestedCropIds, cropId))
                {
                    requestedCropIds.Add(cropId);
                }
            }
        }

        foreach (string cropId in requestedCropIds)
        {
            if (!ContainsCropId(data.preparedCropIds, cropId) &&
                GetStackAmount(data.harvestedCrops, cropId) <= 0)
            {
                unavailableCropId = cropId;
                return false;
            }
        }

        foreach (string preparedCropId in data.preparedCropIds)
        {
            if (!ContainsCropId(requestedCropIds, preparedCropId))
            {
                AddToStack(data.harvestedCrops, preparedCropId, 1);
            }
        }

        foreach (string cropId in requestedCropIds)
        {
            if (!ContainsCropId(data.preparedCropIds, cropId))
            {
                TryRemoveFromStack(data.harvestedCrops, cropId, 1);
            }
        }

        data.preparedCropIds = requestedCropIds;
        SaveData(data);
        unavailableCropId = null;
        return true;
    }

    public static IReadOnlyList<string> TakePreparedCropsForSession()
    {
        GardenSaveData data = LoadData();
        string[] preparedCrops = data.preparedCropIds.ToArray();
        data.preparedCropIds.Clear();
        SaveData(data);
        return preparedCrops;
    }

    public static List<GardenPlotSaveData> LoadPlotsAndAdvanceTime(
        float waterLossPercentPerRealDay,
        DateTime utcNow)
    {
        GardenSaveData data = LoadData();
        AdvancePlotTime(data, waterLossPercentPerRealDay, utcNow);
        SaveData(data);
        return ClonePlots(data.plots);
    }

    public static void SavePlots(IEnumerable<GardenPlotSaveData> plots, DateTime utcNow)
    {
        GardenSaveData data = LoadData();
        data.plots.Clear();

        if (plots != null)
        {
            foreach (GardenPlotSaveData plot in plots)
            {
                if (plot != null)
                {
                    data.plots.Add(plot.Clone());
                }
            }
        }

        data.lastUpdatedUtcTicks = utcNow.Ticks;
        SaveData(data);
    }

    private static void AdvancePlotTime(
        GardenSaveData data,
        float waterLossPercentPerRealDay,
        DateTime utcNow)
    {
        long nowTicks = utcNow.Ticks;

        if (data.lastUpdatedUtcTicks <= 0)
        {
            data.lastUpdatedUtcTicks = nowTicks;
            return;
        }

        double elapsedSeconds = Math.Max(
            0d,
            TimeSpan.FromTicks(nowTicks - data.lastUpdatedUtcTicks).TotalSeconds);
        data.lastUpdatedUtcTicks = nowTicks;

        if (elapsedSeconds <= 0d)
        {
            return;
        }

        float waterLossRate = Mathf.Max(0f, waterLossPercentPerRealDay);

        foreach (GardenPlotSaveData plot in data.plots)
        {
            if (plot == null || string.IsNullOrWhiteSpace(plot.cropId))
            {
                continue;
            }

            plot.waterPercent = Mathf.Clamp(plot.waterPercent, 0f, 100f);
            float secondsWithWater = waterLossRate <= 0f
                ? (float)elapsedSeconds
                : Mathf.Min(
                    (float)elapsedSeconds,
                    plot.waterPercent / waterLossRate * SecondsPerRealDay);

            if (plot.remainingGrowthSeconds > 0f && secondsWithWater > 0f)
            {
                plot.remainingGrowthSeconds = Mathf.Max(
                    0f,
                    plot.remainingGrowthSeconds - secondsWithWater);
            }

            if (waterLossRate > 0f)
            {
                plot.waterPercent = Mathf.Max(
                    0f,
                    plot.waterPercent -
                    ((float)elapsedSeconds / SecondsPerRealDay * waterLossRate));
            }
        }
    }

    private static GardenSaveData LoadData()
    {
        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        GardenSaveData data = string.IsNullOrWhiteSpace(json)
            ? new GardenSaveData()
            : JsonUtility.FromJson<GardenSaveData>(json);

        if (data == null)
        {
            data = new GardenSaveData();
        }

        data.EnsureCollections();
        return data;
    }

    private static void SaveData(GardenSaveData data)
    {
        data.EnsureCollections();
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    private static int GetStackAmount(List<GardenItemStack> stacks, string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return 0;
        }

        foreach (GardenItemStack stack in stacks)
        {
            if (stack != null && string.Equals(stack.itemId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                return Mathf.Max(0, stack.amount);
            }
        }

        return 0;
    }

    private static bool ContainsCropId(IEnumerable<string> cropIds, string cropId)
    {
        if (cropIds == null || string.IsNullOrWhiteSpace(cropId))
        {
            return false;
        }

        foreach (string existingCropId in cropIds)
        {
            if (string.Equals(existingCropId, cropId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void AddToStack(List<GardenItemStack> stacks, string itemId, int amount)
    {
        foreach (GardenItemStack stack in stacks)
        {
            if (stack != null && string.Equals(stack.itemId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                stack.amount = Mathf.Max(0, stack.amount + amount);
                return;
            }
        }

        stacks.Add(new GardenItemStack(itemId, amount));
    }

    private static bool TryRemoveFromStack(List<GardenItemStack> stacks, string itemId, int amount)
    {
        if (string.IsNullOrWhiteSpace(itemId) || amount <= 0)
        {
            return false;
        }

        for (int index = 0; index < stacks.Count; index++)
        {
            GardenItemStack stack = stacks[index];

            if (stack == null || !string.Equals(stack.itemId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (stack.amount < amount)
            {
                return false;
            }

            stack.amount -= amount;

            if (stack.amount <= 0)
            {
                stacks.RemoveAt(index);
            }

            return true;
        }

        return false;
    }

    private static List<GardenPlotSaveData> ClonePlots(List<GardenPlotSaveData> plots)
    {
        List<GardenPlotSaveData> clonedPlots = new List<GardenPlotSaveData>(plots.Count);

        foreach (GardenPlotSaveData plot in plots)
        {
            if (plot != null)
            {
                clonedPlots.Add(plot.Clone());
            }
        }

        return clonedPlots;
    }
}
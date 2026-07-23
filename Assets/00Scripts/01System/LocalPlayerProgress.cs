using UnityEngine;

public readonly struct LocalPlayerProgressSnapshot
{
    public LocalPlayerProgressSnapshot(
        int crystals,
        int water,
        int cubesDestroyed,
        int crystalsFound,
        int monstersDestroyed)
    {
        Crystals = crystals;
        Water = water;
        CubesDestroyed = cubesDestroyed;
        CrystalsFound = crystalsFound;
        MonstersDestroyed = monstersDestroyed;
    }

    public int Crystals { get; }
    public int Water { get; }
    public int CubesDestroyed { get; }
    public int CrystalsFound { get; }
    public int MonstersDestroyed { get; }
}

public static class LocalPlayerProgress
{
    private const string KeyPrefix = "DiggingDeeper.PlayerProgress.";
    private const string CrystalsKey = KeyPrefix + "Crystals";
    private const string WaterKey = KeyPrefix + "Water";
    private const string CubesDestroyedKey = KeyPrefix + "CubesDestroyed";
    private const string CrystalsFoundKey = KeyPrefix + "CrystalsFound";
    private const string MonstersDestroyedKey = KeyPrefix + "MonstersDestroyed";
    private const string LegacyCrystalsKey = KeyPrefix + "Diamonds";
    private const string LegacyWaterKey = KeyPrefix + "Potions";
    private const string LegacyCrystalsFoundKey = KeyPrefix + "DiamondsFound";

    public static LocalPlayerProgressSnapshot GetSnapshot()
    {
        EnsureResourceKeyMigration();
        return new LocalPlayerProgressSnapshot(
            GetValue(CrystalsKey),
            GetValue(WaterKey),
            GetValue(CubesDestroyedKey),
            GetValue(CrystalsFoundKey),
            GetValue(MonstersDestroyedKey));
    }

    public static void Reset()
    {
        EnsureResourceKeyMigration();
        PlayerPrefs.DeleteKey(CrystalsKey);
        PlayerPrefs.DeleteKey(WaterKey);
        PlayerPrefs.DeleteKey(CubesDestroyedKey);
        PlayerPrefs.DeleteKey(CrystalsFoundKey);
        PlayerPrefs.DeleteKey(MonstersDestroyedKey);
        PlayerPrefs.DeleteKey(LegacyCrystalsKey);
        PlayerPrefs.DeleteKey(LegacyWaterKey);
        PlayerPrefs.DeleteKey(LegacyCrystalsFoundKey);
        GardenPlayerProgress.Reset();
        PlayerPrefs.Save();
    }

    public static void SaveInventory(int crystals, int water)
    {
        EnsureResourceKeyMigration();
        PlayerPrefs.SetInt(CrystalsKey, Mathf.Max(0, crystals));
        PlayerPrefs.SetInt(WaterKey, Mathf.Max(0, water));
        PlayerPrefs.Save();
    }

    public static void AddCubesDestroyed(int amount)
    {
        AddValue(CubesDestroyedKey, amount);
    }

    public static void AddCrystalsFound(int amount)
    {
        AddValue(CrystalsFoundKey, amount);
    }

    public static void AddMonstersDestroyed(int amount)
    {
        AddValue(MonstersDestroyedKey, amount);
    }

    private static int GetValue(string key)
    {
        return Mathf.Max(0, PlayerPrefs.GetInt(key, 0));
    }

    private static void AddValue(string key, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        EnsureResourceKeyMigration();
        PlayerPrefs.SetInt(key, GetValue(key) + amount);
        PlayerPrefs.Save();
    }

    private static void EnsureResourceKeyMigration()
    {
        bool migrated = false;
        migrated |= MigrateKey(LegacyCrystalsKey, CrystalsKey);
        migrated |= MigrateKey(LegacyWaterKey, WaterKey);
        migrated |= MigrateKey(LegacyCrystalsFoundKey, CrystalsFoundKey);

        if (migrated)
        {
            PlayerPrefs.Save();
        }
    }

    private static bool MigrateKey(string legacyKey, string currentKey)
    {
        if (!PlayerPrefs.HasKey(legacyKey))
        {
            return false;
        }

        if (!PlayerPrefs.HasKey(currentKey))
        {
            PlayerPrefs.SetInt(currentKey, Mathf.Max(0, PlayerPrefs.GetInt(legacyKey, 0)));
        }

        PlayerPrefs.DeleteKey(legacyKey);
        return true;
    }
}
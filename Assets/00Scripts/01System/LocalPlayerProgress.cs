using UnityEngine;

public readonly struct LocalPlayerProgressSnapshot
{
    public LocalPlayerProgressSnapshot(
        int diamonds,
        int potions,
        int cubesDestroyed,
        int diamondsFound,
        int monstersDestroyed)
    {
        Diamonds = diamonds;
        Potions = potions;
        CubesDestroyed = cubesDestroyed;
        DiamondsFound = diamondsFound;
        MonstersDestroyed = monstersDestroyed;
    }

    public int Diamonds { get; }
    public int Potions { get; }
    public int CubesDestroyed { get; }
    public int DiamondsFound { get; }
    public int MonstersDestroyed { get; }
}

public static class LocalPlayerProgress
{
    private const string KeyPrefix = "DiggingDeeper.PlayerProgress.";
    private const string DiamondsKey = KeyPrefix + "Diamonds";
    private const string PotionsKey = KeyPrefix + "Potions";
    private const string CubesDestroyedKey = KeyPrefix + "CubesDestroyed";
    private const string DiamondsFoundKey = KeyPrefix + "DiamondsFound";
    private const string MonstersDestroyedKey = KeyPrefix + "MonstersDestroyed";

    public static LocalPlayerProgressSnapshot GetSnapshot()
    {
        return new LocalPlayerProgressSnapshot(
            GetValue(DiamondsKey),
            GetValue(PotionsKey),
            GetValue(CubesDestroyedKey),
            GetValue(DiamondsFoundKey),
            GetValue(MonstersDestroyedKey));
    }

    public static void Reset()
    {
        PlayerPrefs.DeleteKey(DiamondsKey);
        PlayerPrefs.DeleteKey(PotionsKey);
        PlayerPrefs.DeleteKey(CubesDestroyedKey);
        PlayerPrefs.DeleteKey(DiamondsFoundKey);
        PlayerPrefs.DeleteKey(MonstersDestroyedKey);
        GardenPlayerProgress.Reset();
        PlayerPrefs.Save();
    }

    public static void SaveInventory(int diamonds, int potions)
    {
        PlayerPrefs.SetInt(DiamondsKey, Mathf.Max(0, diamonds));
        PlayerPrefs.SetInt(PotionsKey, Mathf.Max(0, potions));
        PlayerPrefs.Save();
    }

    public static void AddCubesDestroyed(int amount)
    {
        AddValue(CubesDestroyedKey, amount);
    }

    public static void AddDiamondsFound(int amount)
    {
        AddValue(DiamondsFoundKey, amount);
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

        PlayerPrefs.SetInt(key, GetValue(key) + amount);
        PlayerPrefs.Save();
    }
}
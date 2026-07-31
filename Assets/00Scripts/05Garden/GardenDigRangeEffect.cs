using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenDigRangeEffect",
    menuName = "Digging Deeper/Garden/Effects/Dig Range")]
public sealed class GardenDigRangeEffect : GardenSessionEffectDefinition
{
    [SerializeField, Min(0.01f)]
    private float rangeMultiplier = 1.5f;

    public override void Apply(GardenSessionBuffController sessionBuffs)
    {
        if (sessionBuffs != null)
        {
            sessionBuffs.ApplyDigRangeMultiplier(rangeMultiplier);
        }
    }

    public static GardenDigRangeEffect CreateRuntime(float multiplier)
    {
        GardenDigRangeEffect effect =
            CreateInstance<GardenDigRangeEffect>();

        effect.hideFlags = HideFlags.DontSave;
        effect.rangeMultiplier = multiplier;
        return effect;
    }
}
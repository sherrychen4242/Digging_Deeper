using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenHealthRegenerationEffect",
    menuName = "Digging Deeper/Garden/Effects/Health Regeneration")]
public sealed class GardenHealthRegenerationEffect
    : GardenSessionEffectDefinition
{
    [SerializeField, Range(0.01f, 1f)]
    private float maximumHealthPercentPerTick = 0.01f;

    [SerializeField, Min(0.1f)]
    private float tickIntervalSeconds = 10f;

    public override void Apply(GardenSessionBuffController sessionBuffs)
    {
        if (sessionBuffs != null)
        {
            sessionBuffs.ApplyHealthRegeneration(
                maximumHealthPercentPerTick,
                tickIntervalSeconds);
        }
    }

    public static GardenHealthRegenerationEffect CreateRuntime(
        float healthPercentPerTick,
        float intervalSeconds)
    {
        GardenHealthRegenerationEffect effect =
            CreateInstance<GardenHealthRegenerationEffect>();

        effect.hideFlags = HideFlags.DontSave;
        effect.maximumHealthPercentPerTick = healthPercentPerTick;
        effect.tickIntervalSeconds = intervalSeconds;
        return effect;
    }
}
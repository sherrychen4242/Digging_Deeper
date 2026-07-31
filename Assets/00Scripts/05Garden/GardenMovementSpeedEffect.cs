using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenMovementSpeedEffect",
    menuName = "Digging Deeper/Garden/Effects/Movement Speed")]
public sealed class GardenMovementSpeedEffect : GardenSessionEffectDefinition
{
    [SerializeField, Min(0.01f)]
    private float speedMultiplier = 1.2f;

    public override void Apply(GardenSessionBuffController sessionBuffs)
    {
        if (sessionBuffs != null)
        {
            sessionBuffs.ApplyMovementSpeedMultiplier(speedMultiplier);
        }
    }

    public static GardenMovementSpeedEffect CreateRuntime(float multiplier)
    {
        GardenMovementSpeedEffect effect =
            CreateInstance<GardenMovementSpeedEffect>();

        effect.hideFlags = HideFlags.DontSave;
        effect.speedMultiplier = multiplier;
        return effect;
    }
}
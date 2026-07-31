using UnityEngine;

public abstract class GardenSessionEffectDefinition : ScriptableObject
{
    public abstract void Apply(GardenSessionBuffController sessionBuffs);
}

// public abstract class GardenSessionEffectDefinition : ScriptableObject
// {
//     public abstract void Apply(GardenSessionBuffController sessionBuffs);
// }

// [CreateAssetMenu(
//     fileName = "GardenMovementSpeedEffect",
//     menuName = "Digging Deeper/Garden/Effects/Movement Speed")]
// public sealed class GardenMovementSpeedEffect : GardenSessionEffectDefinition
// {
//     [SerializeField, Min(0.01f)] private float speedMultiplier = 1.2f;

//     public override void Apply(GardenSessionBuffController sessionBuffs)
//     {
//         if (sessionBuffs != null)
//         {
//             sessionBuffs.ApplyMovementSpeedMultiplier(speedMultiplier);
//         }
//     }

//     public static GardenMovementSpeedEffect CreateRuntime(float multiplier)
//     {
//         GardenMovementSpeedEffect effect = CreateInstance<GardenMovementSpeedEffect>();
//         effect.hideFlags = HideFlags.DontSave;
//         effect.speedMultiplier = multiplier;
//         return effect;
//     }
// }

// [CreateAssetMenu(
//     fileName = "GardenDigRangeEffect",
//     menuName = "Digging Deeper/Garden/Effects/Dig Range")]
// public sealed class GardenDigRangeEffect : GardenSessionEffectDefinition
// {
//     [SerializeField, Min(0.01f)] private float rangeMultiplier = 1.5f;

//     public override void Apply(GardenSessionBuffController sessionBuffs)
//     {
//         if (sessionBuffs != null)
//         {
//             sessionBuffs.ApplyDigRangeMultiplier(rangeMultiplier);
//         }
//     }

//     public static GardenDigRangeEffect CreateRuntime(float multiplier)
//     {
//         GardenDigRangeEffect effect = CreateInstance<GardenDigRangeEffect>();
//         effect.hideFlags = HideFlags.DontSave;
//         effect.rangeMultiplier = multiplier;
//         return effect;
//     }
// }

// [CreateAssetMenu(
//     fileName = "GardenHealthRegenerationEffect",
//     menuName = "Digging Deeper/Garden/Effects/Health Regeneration")]
// public sealed class GardenHealthRegenerationEffect : GardenSessionEffectDefinition
// {
//     [SerializeField, Range(0.01f, 1f)] private float maximumHealthPercentPerTick = 0.01f;
//     [SerializeField, Min(0.1f)] private float tickIntervalSeconds = 10f;

//     public override void Apply(GardenSessionBuffController sessionBuffs)
//     {
//         if (sessionBuffs != null)
//         {
//             sessionBuffs.ApplyHealthRegeneration(
//                 maximumHealthPercentPerTick,
//                 tickIntervalSeconds);
//         }
//     }

//     public static GardenHealthRegenerationEffect CreateRuntime(
//         float healthPercentPerTick,
//         float intervalSeconds)
//     {
//         GardenHealthRegenerationEffect effect = CreateInstance<GardenHealthRegenerationEffect>();
//         effect.hideFlags = HideFlags.DontSave;
//         effect.maximumHealthPercentPerTick = healthPercentPerTick;
//         effect.tickIntervalSeconds = intervalSeconds;
//         return effect;
//     }
// }
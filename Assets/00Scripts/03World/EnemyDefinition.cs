using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyDefinition : MonoBehaviour
{
    [Header("Combat")]
    [SerializeField, Min(1)] private int maximumHealth = 100;
    [SerializeField, Min(1)] private int attackDamage = 10;
    [SerializeField, Min(0.05f)] private float attackCooldown = 1f;
    [SerializeField, Min(0.1f)] private float attackDistance = 1.25f;
    [SerializeField, Min(0.05f)] private float projectileHitRadius = 0.65f;

    [Header("Navigation")]
    [SerializeField, Min(0.1f)] private float movementSpeed = 2f;
    [SerializeField, Min(0.05f)] private float agentRadius = 0.35f;
    [SerializeField, Min(0.1f)] private float agentHeight = 1.8f;
    [SerializeField] private float agentBaseOffset;
    [SerializeField, Min(0.1f)] private float agentAcceleration = 12f;
    [SerializeField, Min(1f)] private float agentAngularSpeed = 360f;

    [Header("Surface Traversal")]
    [SerializeField, Min(0.02f)] private float surfaceOffset = 0.2f;
    [SerializeField, Min(0.05f)] private float surfacePathReplanInterval = 0.25f;
    [SerializeField, Min(1f)] private float surfaceRotationSpeed = 12f;
    [SerializeField, Min(0.1f)] private float surfaceSnapDistance = 1.25f;

    [Header("Jump")]
    [SerializeField, Min(0f)] private float jumpCooldown = 2f;
    [SerializeField, Min(0.1f)] private float maximumJumpHorizontalDistance = 4.5f;
    [SerializeField, Min(0f)] private float maximumJumpVerticalDistance = 2.5f;
    [SerializeField, Min(0.05f)] private float jumpDuration = 0.55f;
    [SerializeField, Min(0f)] private float jumpArcHeight = 1.25f;
    [SerializeField, Min(0.01f)] private float jumpClearanceRadius = 0.12f;

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField] private string runningBoolParameter = "IsRunning";
    [SerializeField] private string attackTriggerParameter = "Attack";
    [SerializeField] private string hitTriggerParameter = "Hit";
    [SerializeField] private string deathTriggerParameter = "Death";
    [SerializeField, Min(0f)] private float deathBodyDestroyDelay = 2f;

    [Header("Health Bar")]
    [SerializeField] private Transform healthBarAnchor;
    [SerializeField] private Vector3 healthBarLocalOffset = new Vector3(0f, 2.2f, 0f);

    public int MaximumHealth => Mathf.Max(1, maximumHealth);
    public int AttackDamage => Mathf.Max(1, attackDamage);
    public float AttackCooldown => Mathf.Max(0.05f, attackCooldown);
    public float AttackDistance => Mathf.Max(0.1f, attackDistance);
    public float ProjectileHitRadius => Mathf.Max(0.05f, projectileHitRadius);
    public float MovementSpeed => Mathf.Max(0.1f, movementSpeed);
    public float AgentRadius => Mathf.Max(0.05f, agentRadius);
    public float AgentHeight => Mathf.Max(0.1f, agentHeight);
    public float AgentBaseOffset => agentBaseOffset;
    public float AgentAcceleration => Mathf.Max(0.1f, agentAcceleration);
    public float AgentAngularSpeed => Mathf.Max(1f, agentAngularSpeed);
    public float SurfaceOffset => Mathf.Max(0.02f, surfaceOffset);
    public float SurfacePathReplanInterval => Mathf.Max(0.05f, surfacePathReplanInterval);
    public float SurfaceRotationSpeed => Mathf.Max(1f, surfaceRotationSpeed);
    public float SurfaceSnapDistance => Mathf.Max(0.1f, surfaceSnapDistance);
    public float JumpCooldown => Mathf.Max(0f, jumpCooldown);
    public float MaximumJumpHorizontalDistance => Mathf.Max(0.1f, maximumJumpHorizontalDistance);
    public float MaximumJumpVerticalDistance => Mathf.Max(0f, maximumJumpVerticalDistance);
    public float JumpDuration => Mathf.Max(0.05f, jumpDuration);
    public float JumpArcHeight => Mathf.Max(0f, jumpArcHeight);
    public float JumpClearanceRadius => Mathf.Max(0.01f, jumpClearanceRadius);
    public string RunningBoolParameter => runningBoolParameter;
    public string AttackTriggerParameter => attackTriggerParameter;
    public string HitTriggerParameter => hitTriggerParameter;
    public string DeathTriggerParameter => deathTriggerParameter;
    public float DeathBodyDestroyDelay => Mathf.Max(0f, deathBodyDestroyDelay);
    public Vector3 HealthBarLocalOffset => healthBarLocalOffset;

    public Animator ResolveAnimator()
    {
        return animator != null ? animator : GetComponentInChildren<Animator>(true);
    }

    public Transform ResolveHealthBarAnchor()
    {
        return healthBarAnchor != null ? healthBarAnchor : transform;
    }
}
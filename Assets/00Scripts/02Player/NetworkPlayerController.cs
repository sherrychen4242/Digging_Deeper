using Photon.Pun;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PhotonView))]
public sealed class NetworkPlayerController : MonoBehaviourPun
{
    private const float NameTagVerticalOffset = 0.35f;
    private const float NameTagFontSize = 4f;
    private const float MaximumMoveStepDistance = 0.2f;
    private const string LocomotionLayerName = "Locomotion";
    private const string ActionLayerName = "Action";
    private const string HitReactionLayerName = "Hit Reaction";
    private const string DeathLayerName = "Death";
    private static Camera cachedViewerCamera;
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int IsDiggingHash = Animator.StringToHash("IsDigging");
    private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
    private static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");
    private static readonly int IsHitHash = Animator.StringToHash("IsHit");
    private static readonly int DiggingAnimationSpeedHash =
        Animator.StringToHash("DiggingAnimationSpeed");
    private static readonly int AttackingAnimationSpeedHash =
        Animator.StringToHash("AttackingAnimationSpeed");
    private static readonly int HitAnimationSpeedHash =
        Animator.StringToHash("HitAnimationSpeed");
    private static readonly int IdleStateHash = Animator.StringToHash("Locomotion.Idle");
    private static readonly int BiteAttackStateHash = Animator.StringToHash("Action.Bite Attack");
    private static readonly int ProjectileAttackStateHash =
        Animator.StringToHash("Action.Projectile Attack");
    private static readonly int TakeDamageStateHash =
        Animator.StringToHash("Hit Reaction.Take Damage");

    [Header("Movement")]
    [SerializeField] private float movementSpeed = 5f;
    [SerializeField] private float mouseSensitivity = 150f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private float maxLookAngle = 60f;

    [Header("Jumping")]
    [SerializeField] private float jumpHeight = 3f;
    [SerializeField] private int maximumJumpCount = 3;

    [Header("Respawning")]
    [SerializeField, Min(0f)] private float fallRespawnDistanceBelowWorld = 5f;

    [Header("Worm Animation")]
    [SerializeField] private Animator wormAnimator;
    [SerializeField, Min(0.01f)] private float diggingAnimationDuration = 0.25f;
    [SerializeField, Min(0.01f)] private float attackingAnimationDuration = 0.35f;
    [SerializeField, Min(0.01f)] private float hitAnimationDuration = 0.25f;
    [SerializeField, Min(0.01f)] private float deathAnimationDuration = 1f;

    [Header("Camera")]
    [SerializeField] private Camera localPlayerCamera;
    [SerializeField] private float cameraFocusHeightOffset = 0.35f;

    [Header("Earth Debris")]
    [SerializeField] private Transform earthDebrisLaunchPoint;

    public Camera LocalPlayerCamera => localPlayerCamera;
    public Transform EarthDebrisLaunchPoint => earthDebrisLaunchPoint;
    public float DeathAnimationDuration => deathAnimationDuration;

    private CharacterController characterController;
    private PlayerStats playerStats;
    private float verticalVelocity;
    private int jumpsUsed;
    private float cameraPitch;
    private float gardenMovementSpeedMultiplier = 1f;
    private bool isQuestionInputBlocked;
    private float diggingAnimationEndTime;
    private float attackingAnimationEndTime;
    private float hitAnimationEndTime;
    private float diggingAnimationClipDuration;
    private float attackingAnimationClipDuration;
    private float hitAnimationClipDuration;
    private int locomotionAnimationLayer = -1;
    private int actionAnimationLayer = -1;
    private int hitReactionAnimationLayer = -1;
    private int deathAnimationLayer = -1;
    private bool isMovingAnimation;
    private bool isDeadAnimation;
    private Transform nameTagTransform;
    private TextMeshPro nameTagText;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        diggingAnimationDuration = Mathf.Max(0.01f, diggingAnimationDuration);
        attackingAnimationDuration = Mathf.Max(0.01f, attackingAnimationDuration);
        hitAnimationDuration = Mathf.Max(0.01f, hitAnimationDuration);
        deathAnimationDuration = Mathf.Max(0.01f, deathAnimationDuration);

        if (wormAnimator == null)
        {
            wormAnimator = GetComponentInChildren<Animator>(true);
        }

        diggingAnimationClipDuration = GetAnimationClipDuration(
            "Bite Attack",
            diggingAnimationDuration);
        attackingAnimationClipDuration = GetAnimationClipDuration(
            "Projectile Attack",
            attackingAnimationDuration);
        hitAnimationClipDuration = GetAnimationClipDuration(
            "Take Damage",
            hitAnimationDuration);
        deathAnimationDuration = GetAnimationClipDuration("Take 001", deathAnimationDuration);
        locomotionAnimationLayer = GetAnimatorLayerIndex(LocomotionLayerName);
        actionAnimationLayer = GetAnimatorLayerIndex(ActionLayerName);
        hitReactionAnimationLayer = GetAnimatorLayerIndex(HitReactionLayerName);
        deathAnimationLayer = GetAnimatorLayerIndex(DeathLayerName);
        SetAnimatorLayerWeight(deathAnimationLayer, 0f);

        ConfigureTransientAnimationSpeed(
            DiggingAnimationSpeedHash,
            diggingAnimationClipDuration,
            diggingAnimationDuration);
        ConfigureTransientAnimationSpeed(
            AttackingAnimationSpeedHash,
            attackingAnimationClipDuration,
            attackingAnimationDuration);
        ConfigureTransientAnimationSpeed(
            HitAnimationSpeedHash,
            hitAnimationClipDuration,
            hitAnimationDuration);

        SetAnimatorBool(IsMovingHash, false);
        SetAnimatorBool(IsDiggingHash, false);
        SetAnimatorBool(IsDeadHash, false);
        SetAnimatorBool(IsAttackingHash, false);
        SetAnimatorBool(IsHitHash, false);

        playerStats = GetComponent<PlayerStats>();

        if (playerStats == null)
        {
            playerStats = gameObject.AddComponent<PlayerStats>();
            photonView.RefreshRpcMonoBehaviourCache();
        }

        if (GetComponent<VoxelInteractor>() == null)
        {
            gameObject.AddComponent<VoxelInteractor>();
        }

        CreateNameTag();

        if (!photonView.IsMine)
        {
            DisableLocalComponents();
        }
    }

    private void Start()
    {
        if (!photonView.IsMine || isQuestionInputBlocked)
        {
            return;
        }

        if (localPlayerCamera != null)
        {
            localPlayerCamera.transform.localPosition +=
                UnityEngine.Vector3.up * cameraFocusHeightOffset;
            cameraPitch = NormalizeAngle(localPlayerCamera.transform.localEulerAngles.x);
            cachedViewerCamera = localPlayerCamera;
        }

        characterController.detectCollisions = true;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        UpdateTransientAnimationStates();

        // A client may only process input for the player object it owns.
        if (!photonView.IsMine)
        {
            return;
        }

        if (Time.timeScale <= Mathf.Epsilon)
        {
            SetMovingAnimation(false);
            return;
        }

        if (playerStats != null && !playerStats.IsAlive)
        {
            SetMovingAnimation(false);
            return;
        }

        if (playerStats != null && HasFallenBelowWorld())
        {
            playerStats.RequestFallRespawn();
            return;
        }

        if (isQuestionInputBlocked)
        {
            return;
        }

        if (playerStats != null &&
            (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)))
        {
            playerStats.RequestUseWater();
        }

        RotatePlayer();
        MovePlayer();

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private bool HasFallenBelowWorld()
    {
        ProceduralVoxelWorld world = ProceduralVoxelWorld.Instance;

        if (world == null)
        {
            return false;
        }

        float worldBottomY = world.transform.TransformPoint(Vector3.zero).y;
        return transform.position.y < worldBottomY - fallRespawnDistanceBelowWorld;
    }

    private void LateUpdate()
    {
        UpdateNameTag();
    }

    private void RotatePlayer()
    {
        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        float rotationAmount =
            mouseX *
            mouseSensitivity *
            Time.deltaTime;

        transform.Rotate(UnityEngine.Vector3.up, rotationAmount);

        if (localPlayerCamera == null)
        {
            return;
        }

        float pitchAmount =
            mouseY *
            mouseSensitivity *
            Time.deltaTime;

        cameraPitch = Mathf.Clamp(cameraPitch - pitchAmount, -maxLookAngle, maxLookAngle);
        localPlayerCamera.transform.localRotation = UnityEngine.Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    private void MovePlayer()
    {
        float horizontalInput = Input.GetAxisRaw("Horizontal");
        float verticalInput = Input.GetAxisRaw("Vertical");

        UnityEngine.Vector3 horizontalMovement =
            transform.right * horizontalInput +
            transform.forward * verticalInput;

        horizontalMovement = UnityEngine.Vector3.ClampMagnitude(horizontalMovement, 1f);
        SetMovingAnimation(horizontalMovement.sqrMagnitude > Mathf.Epsilon);

        if (characterController.isGrounded && verticalVelocity <= 0f)
        {
            verticalVelocity = -2f;
            jumpsUsed = 0;
        }

        if (Input.GetKeyDown(KeyCode.Space) && jumpsUsed < maximumJumpCount)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpsUsed++;
            AudioManager.PlaySound(AudioCue.WormJump);
        }

        verticalVelocity += gravity * Time.deltaTime;

        UnityEngine.Vector3 finalMovement =
            horizontalMovement * (movementSpeed * gardenMovementSpeedMultiplier) +
            UnityEngine.Vector3.up * verticalVelocity;

        Vector3 frameDisplacement = finalMovement * Time.deltaTime;
        float displacementMagnitude = frameDisplacement.magnitude;

        if (displacementMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        int stepCount = Mathf.Max(1, Mathf.CeilToInt(displacementMagnitude / MaximumMoveStepDistance));
        Vector3 stepDisplacement = frameDisplacement / stepCount;

        for (int stepIndex = 0; stepIndex < stepCount; stepIndex++)
        {
            characterController.Move(stepDisplacement);
        }
    }

    public void RespawnAt(Vector3 position)
    {
        SetDeadAnimation(false);
        ApplyMovingAnimation(false);

        if (characterController == null)
        {
            transform.position = position;
            return;
        }

        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        transform.position = position;
        verticalVelocity = 0f;
        jumpsUsed = 0;
        characterController.enabled = wasEnabled;
    }

    public void PlayDiggingAnimationOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (PhotonNetwork.InRoom)
        {
            photonView.RPC(nameof(ApplyDiggingAnimation), RpcTarget.All);
            return;
        }

        ApplyDiggingAnimation();
    }

    public void PlayAttackingAnimationOnMaster(float animationDuration)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        float resolvedAnimationDuration = Mathf.Max(0.01f, animationDuration);

        if (PhotonNetwork.InRoom)
        {
            photonView.RPC(
                nameof(ApplyAttackingAnimation),
                RpcTarget.All,
                resolvedAnimationDuration);
            return;
        }

        ApplyAttackingAnimation(resolvedAnimationDuration);
    }

    public void PlayHitAnimationOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (PhotonNetwork.InRoom)
        {
            photonView.RPC(nameof(ApplyHitAnimation), RpcTarget.All);
            return;
        }

        ApplyHitAnimation();
    }

    public void SetDeadAnimation(bool isDead)
    {
        isDeadAnimation = isDead;
        SetAnimatorLayerWeight(deathAnimationLayer, isDead ? 1f : 0f);
        SetAnimatorBool(IsDeadHash, isDead);

        if (isDead && photonView.IsMine)
        {
            AudioManager.StopLoopingSound(AudioCue.WormMovement);
        }

        if (!isDead)
        {
            ResetAnimatorToIdle();
            return;
        }

        ApplyMovingAnimation(false);
        ClearTransientAnimations();
    }

    public void SetGardenMovementSpeedMultiplier(float multiplier)
    {
        gardenMovementSpeedMultiplier = Mathf.Max(0f, multiplier);
    }

    public void SetQuestionInputBlocked(bool isBlocked)
    {
        isQuestionInputBlocked = isBlocked;

        if (isBlocked)
        {
            SetMovingAnimation(false);
        }
    }

    [PunRPC]
    private void ApplyMovingAnimation(bool isMoving)
    {
        isMovingAnimation = !isDeadAnimation && isMoving;
        SetAnimatorBool(IsMovingHash, isMovingAnimation);
    }

    [PunRPC]
    private void ApplyDiggingAnimation()
    {
        if (!isDeadAnimation)
        {
            StartTransientAnimation(
                IsDiggingHash,
                BiteAttackStateHash,
                actionAnimationLayer,
                DiggingAnimationSpeedHash,
                diggingAnimationClipDuration,
                diggingAnimationDuration,
                ref diggingAnimationEndTime);
        }
    }

    [PunRPC]
    private void ApplyAttackingAnimation(float animationDuration)
    {
        if (!isDeadAnimation)
        {
            StartTransientAnimation(
                IsAttackingHash,
                ProjectileAttackStateHash,
                actionAnimationLayer,
                AttackingAnimationSpeedHash,
                attackingAnimationClipDuration,
                animationDuration,
                ref attackingAnimationEndTime);
        }
    }

    [PunRPC]
    private void ApplyHitAnimation()
    {
        if (!isDeadAnimation)
        {
            StartTransientAnimation(
                IsHitHash,
                TakeDamageStateHash,
                hitReactionAnimationLayer,
                HitAnimationSpeedHash,
                hitAnimationClipDuration,
                hitAnimationDuration,
                ref hitAnimationEndTime);
        }
    }

    private void SetMovingAnimation(bool isMoving)
    {
        if (isMovingAnimation == isMoving)
        {
            return;
        }

        ApplyMovingAnimation(isMoving);

        if (photonView.IsMine)
        {
            AudioManager.SetLoopingSound(AudioCue.WormMovement, isMoving);
        }

        if (PhotonNetwork.InRoom)
        {
            photonView.RPC(nameof(ApplyMovingAnimation), RpcTarget.Others, isMoving);
        }
    }

    private void StartTransientAnimation(
        int parameterHash,
        int stateHash,
        int layerIndex,
        int speedParameterHash,
        float clipDuration,
        float duration,
        ref float endTime)
    {
        duration = Mathf.Max(0.01f, duration);
        ConfigureTransientAnimationSpeed(speedParameterHash, clipDuration, duration);
        SetAnimatorBool(parameterHash, true);
        RestartTransientAnimation(stateHash, layerIndex);
        endTime = Time.time + duration;
    }

    private void UpdateTransientAnimationStates()
    {
        ClearExpiredTransientAnimation(IsDiggingHash, ref diggingAnimationEndTime);
        ClearExpiredTransientAnimation(IsAttackingHash, ref attackingAnimationEndTime);
        ClearExpiredTransientAnimation(IsHitHash, ref hitAnimationEndTime);
    }

    private void ClearExpiredTransientAnimation(int parameterHash, ref float endTime)
    {
        if (endTime <= 0f || Time.time < endTime)
        {
            return;
        }

        endTime = 0f;
        SetAnimatorBool(parameterHash, false);
    }

    private void ClearTransientAnimations()
    {
        diggingAnimationEndTime = 0f;
        attackingAnimationEndTime = 0f;
        hitAnimationEndTime = 0f;
        SetAnimatorBool(IsDiggingHash, false);
        SetAnimatorBool(IsAttackingHash, false);
        SetAnimatorBool(IsHitHash, false);
    }

    private void SetAnimatorBool(int parameterHash, bool value)
    {
        if (wormAnimator != null)
        {
            wormAnimator.SetBool(parameterHash, value);
        }
    }

    private void SetAnimatorLayerWeight(int layerIndex, float weight)
    {
        if (wormAnimator != null && layerIndex >= 0)
        {
            wormAnimator.SetLayerWeight(layerIndex, weight);
        }
    }

    private void ResetAnimatorToIdle()
    {
        if (wormAnimator == null)
        {
            return;
        }

        wormAnimator.Rebind();
        ConfigureTransientAnimationSpeed(
            DiggingAnimationSpeedHash,
            diggingAnimationClipDuration,
            diggingAnimationDuration);
        ConfigureTransientAnimationSpeed(
            AttackingAnimationSpeedHash,
            attackingAnimationClipDuration,
            attackingAnimationDuration);
        ConfigureTransientAnimationSpeed(
            HitAnimationSpeedHash,
            hitAnimationClipDuration,
            hitAnimationDuration);
        SetAnimatorLayerWeight(deathAnimationLayer, 0f);
        SetAnimatorBool(IsMovingHash, false);
        SetAnimatorBool(IsDiggingHash, false);
        SetAnimatorBool(IsDeadHash, false);
        SetAnimatorBool(IsAttackingHash, false);
        SetAnimatorBool(IsHitHash, false);

        if (locomotionAnimationLayer >= 0 &&
            wormAnimator.HasState(locomotionAnimationLayer, IdleStateHash))
        {
            wormAnimator.Play(IdleStateHash, locomotionAnimationLayer, 0f);
        }

        wormAnimator.Update(0f);
    }

    private int GetAnimatorLayerIndex(string layerName)
    {
        return wormAnimator != null ? wormAnimator.GetLayerIndex(layerName) : -1;
    }

    private void ConfigureTransientAnimationSpeed(
        int speedParameterHash,
        float clipDuration,
        float targetDuration)
    {
        if (wormAnimator == null)
        {
            return;
        }

        wormAnimator.SetFloat(
            speedParameterHash,
            Mathf.Max(0.01f, clipDuration / Mathf.Max(0.01f, targetDuration)));
    }

    private void RestartTransientAnimation(int stateHash, int layerIndex)
    {
        if (wormAnimator != null && layerIndex >= 0 && wormAnimator.HasState(layerIndex, stateHash))
        {
            wormAnimator.Play(stateHash, layerIndex, 0f);
        }
    }

    private float GetAnimationClipDuration(string clipName, float fallbackDuration)
    {
        if (wormAnimator == null || wormAnimator.runtimeAnimatorController == null)
        {
            return fallbackDuration;
        }

        foreach (AnimationClip animationClip in wormAnimator.runtimeAnimatorController.animationClips)
        {
            if (animationClip != null && animationClip.name == clipName && animationClip.length > 0f)
            {
                return animationClip.length;
            }
        }

        return fallbackDuration;
    }

    private void DisableLocalComponents()
    {
        if (localPlayerCamera != null)
        {
            localPlayerCamera.gameObject.SetActive(false);
        }
    }

    private void CreateNameTag()
    {
        GameObject nameTagObject = new GameObject("PlayerNameTag");
        nameTagObject.transform.SetParent(transform, false);
        nameTagTransform = nameTagObject.transform;
        nameTagTransform.localPosition = GetNameTagLocalPosition();

        nameTagText = nameTagObject.AddComponent<TextMeshPro>();
        nameTagText.text = GetPlayerDisplayName();
        nameTagText.fontSize = NameTagFontSize;
        nameTagText.alignment = TextAlignmentOptions.Center;
        nameTagText.color = Color.white;
        nameTagText.outlineWidth = 0.2f;
        nameTagText.enableWordWrapping = false;
        nameTagText.raycastTarget = false;

        if (photonView.IsMine)
        {
            nameTagObject.SetActive(false);
        }
    }

    private void UpdateNameTag()
    {
        if (nameTagTransform == null || !nameTagTransform.gameObject.activeSelf)
        {
            return;
        }

        nameTagTransform.localPosition = GetNameTagLocalPosition();

        string displayName = GetPlayerDisplayName();

        if (nameTagText != null && nameTagText.text != displayName)
        {
            nameTagText.text = displayName;
        }

        Camera viewerCamera = GetViewerCamera();

        if (viewerCamera == null)
        {
            return;
        }

        Vector3 directionToCamera =
            viewerCamera.transform.position -
            nameTagTransform.position;

        if (directionToCamera.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        nameTagTransform.rotation = Quaternion.LookRotation(directionToCamera.normalized);
    }

    private Vector3 GetNameTagLocalPosition()
    {
        float verticalPosition =
            characterController.center.y +
            (characterController.height * 0.5f) +
            NameTagVerticalOffset;

        return Vector3.up * verticalPosition;
    }

    private string GetPlayerDisplayName()
    {
        if (photonView.Owner != null && !string.IsNullOrWhiteSpace(photonView.Owner.NickName))
        {
            return photonView.Owner.NickName;
        }

        return "Miner";
    }

    private static Camera GetViewerCamera()
    {
        if (cachedViewerCamera != null && cachedViewerCamera.isActiveAndEnabled)
        {
            return cachedViewerCamera;
        }

        cachedViewerCamera = FindFirstObjectByType<Camera>();
        return cachedViewerCamera;
    }

    private static float NormalizeAngle(float angle)
    {
        if (angle > 180f)
        {
            angle -= 360f;
        }

        return angle;
    }

    private void OnDestroy()
    {
        if (photonView != null && photonView.IsMine)
        {
            AudioManager.StopLoopingSound(AudioCue.WormMovement);
        }
    }
}
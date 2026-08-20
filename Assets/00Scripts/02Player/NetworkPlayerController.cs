using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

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

    [Header("Gamepad")]
    [SerializeField, Range(0.01f, 0.95f)] private float gamepadStickDeadzone = 0.15f;
    [SerializeField, Min(1f)] private float gamepadLookSpeed = 180f;

    [Header("Mobile Controls")]
    [SerializeField, Min(0.01f)] private float mobileLookDegreesPerPixel = 0.15f;

    [Header("Gamepad Lock-On")]
    [SerializeField, Min(1f)] private float lockOnMaximumDistance = 30f;
    [SerializeField, Min(1f)] private float lockOnTurnSpeed = 540f;
    [SerializeField, Min(0f)] private float lockOnTargetHeight = 0.8f;

    [Header("Earth Debris")]
    [SerializeField] private Transform earthDebrisLaunchPoint;

    public Camera LocalPlayerCamera => localPlayerCamera;
    public Transform EarthDebrisLaunchPoint => earthDebrisLaunchPoint;
    public float DeathAnimationDuration => deathAnimationDuration;
    public bool IsUsingGamepad => isUsingGamepad;
    public bool HasLockedTarget => IsControllerLockOnActive;
    public MobileGameplayControls MobileControls => mobileControls;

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
    private bool isUsingGamepad;
    private bool isGamepadLockOnEnabled = true;
    private WorldMonster lockedTarget;
    private EnemyLockOnIndicator lockOnIndicator;
    private Transform nameTagTransform;
    private TextMeshPro nameTagText;
    private MobileGameplayControls mobileControls;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        diggingAnimationDuration = Mathf.Max(0.01f, diggingAnimationDuration);
        attackingAnimationDuration = Mathf.Max(0.01f, attackingAnimationDuration);
        hitAnimationDuration = Mathf.Max(0.01f, hitAnimationDuration);
        deathAnimationDuration = Mathf.Max(0.01f, deathAnimationDuration);
        gamepadStickDeadzone = Mathf.Clamp(gamepadStickDeadzone, 0.01f, 0.95f);
        gamepadLookSpeed = Mathf.Max(1f, gamepadLookSpeed);
        mobileLookDegreesPerPixel = Mathf.Max(0.01f, mobileLookDegreesPerPixel);
        lockOnMaximumDistance = Mathf.Max(1f, lockOnMaximumDistance);
        lockOnTurnSpeed = Mathf.Max(1f, lockOnTurnSpeed);
        lockOnTargetHeight = Mathf.Max(0f, lockOnTargetHeight);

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

        if (photonView.IsMine && MobileGameplayControls.ShouldShowForCurrentDevice())
        {
            mobileControls = GetComponent<MobileGameplayControls>();

            if (mobileControls == null)
            {
                mobileControls = gameObject.AddComponent<MobileGameplayControls>();
            }
        }

        if (photonView.IsMine)
        {
            if (GetComponent<MagicOrbGuideLine>() == null)
            {
                gameObject.AddComponent<MagicOrbGuideLine>();
            }
        }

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

        if (mobileControls == null || !mobileControls.IsActive)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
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

        if (GamepadUiCursor.IsUiCursorActive)
        {
            SetMovingAnimation(false);
            return;
        }

        UpdateInputMode();
        UpdateGamepadLockOn();

        if (playerStats != null &&
            (Input.GetKeyDown(KeyCode.Alpha1) ||
             Input.GetKeyDown(KeyCode.Keypad1) ||
             Gamepad.current?.buttonNorth.wasPressedThisFrame == true ||
             mobileControls?.UseWaterPressedThisFrame == true))
        {
            playerStats.RequestUseWater();
        }

        RotatePlayer();
        MovePlayer();

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            NotifyKeyboardMouseInput();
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
        UpdateLockOnIndicator();
    }

    private void RotatePlayer()
    {
        bool isUsingMobileControls = mobileControls != null && mobileControls.IsActive;
        float mouseX = isUsingMobileControls ? 0f : Input.GetAxis("Mouse X");
        float mouseY = isUsingMobileControls ? 0f : Input.GetAxis("Mouse Y");
        Vector2 mobileLookInput = isUsingMobileControls ? mobileControls.LookDelta : Vector2.zero;

        if (Mathf.Abs(mouseX) > Mathf.Epsilon || Mathf.Abs(mouseY) > Mathf.Epsilon)
        {
            NotifyKeyboardMouseInput();
        }

        if (HasLockedTarget)
        {
            RotateTowardsLockedTarget();
            return;
        }

        Vector2 gamepadLookInput = GetGamepadStickInput(Gamepad.current?.rightStick.ReadValue() ?? Vector2.zero);

        if (gamepadLookInput.sqrMagnitude > Mathf.Epsilon)
        {
            isUsingGamepad = true;
        }

        float rotationAmount =
            ((mouseX * mouseSensitivity) + (gamepadLookInput.x * gamepadLookSpeed)) *
            Time.deltaTime + (mobileLookInput.x * mobileLookDegreesPerPixel);

        transform.Rotate(UnityEngine.Vector3.up, rotationAmount);

        if (localPlayerCamera == null)
        {
            return;
        }

        float pitchAmount =
            ((mouseY * mouseSensitivity) + (gamepadLookInput.y * gamepadLookSpeed)) *
            Time.deltaTime + (mobileLookInput.y * mobileLookDegreesPerPixel);

        cameraPitch = Mathf.Clamp(cameraPitch - pitchAmount, -maxLookAngle, maxLookAngle);
        localPlayerCamera.transform.localRotation = UnityEngine.Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    private void MovePlayer()
    {
        Vector2 mobileMovementInput = mobileControls != null && mobileControls.IsActive
            ? mobileControls.Movement
            : Vector2.zero;
        Vector2 gamepadMovementInput = GetGamepadStickInput(
            Gamepad.current?.leftStick.ReadValue() ?? Vector2.zero);
        float horizontalInput = mobileMovementInput.sqrMagnitude > Mathf.Epsilon
            ? mobileMovementInput.x
            : gamepadMovementInput.sqrMagnitude > Mathf.Epsilon
            ? gamepadMovementInput.x
            : Input.GetAxisRaw("Horizontal");
        float verticalInput = mobileMovementInput.sqrMagnitude > Mathf.Epsilon
            ? mobileMovementInput.y
            : gamepadMovementInput.sqrMagnitude > Mathf.Epsilon
            ? gamepadMovementInput.y
            : Input.GetAxisRaw("Vertical");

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

        if ((Input.GetKeyDown(KeyCode.Space) ||
               Gamepad.current?.buttonSouth.wasPressedThisFrame == true ||
               mobileControls?.JumpPressedThisFrame == true) &&
            jumpsUsed < maximumJumpCount)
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

    public bool TryGetLockedTargetAimPoint(out Vector3 aimPoint)
    {
        if (!HasLockedTarget)
        {
            SetLockedTarget(null);
            aimPoint = default;
            return false;
        }

        aimPoint = lockedTarget.transform.position + (Vector3.up * lockOnTargetHeight);
        return true;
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

    private void UpdateGamepadLockOn()
    {
        Gamepad gamepad = Gamepad.current;

        if (gamepad == null)
        {
            isUsingGamepad = false;
            SetLockedTarget(null);
            return;
        }

        bool swappedTarget = gamepad.dpad.left.wasPressedThisFrame ||
            gamepad.dpad.right.wasPressedThisFrame;
        bool gamepadWasUsed =
            GetGamepadStickInput(gamepad.leftStick.ReadValue()).sqrMagnitude > Mathf.Epsilon ||
            GetGamepadStickInput(gamepad.rightStick.ReadValue()).sqrMagnitude > Mathf.Epsilon ||
            gamepad.buttonSouth.wasPressedThisFrame ||
            gamepad.buttonNorth.wasPressedThisFrame ||
            gamepad.leftTrigger.wasPressedThisFrame ||
            gamepad.rightTrigger.wasPressedThisFrame ||
            swappedTarget;

        if (gamepad.rightStickButton.wasPressedThisFrame)
        {
            isGamepadLockOnEnabled = !isGamepadLockOnEnabled;
            isUsingGamepad = true;

            SetLockedTarget(
                isGamepadLockOnEnabled ? FindBestLockOnTarget() : null);
            return;
        }

        if (!gamepadWasUsed && !isUsingGamepad)
        {
            return;
        }

        if (gamepadWasUsed)
        {
            NotifyGamepadInput();
        }

        if (swappedTarget)
        {
            isGamepadLockOnEnabled = true;
            SwitchLockedTarget(gamepad.dpad.right.wasPressedThisFrame ? 1 : -1);
            return;
        }

        if (isGamepadLockOnEnabled && !IsValidLockOnTarget(lockedTarget))
        {
            SetLockedTarget(FindBestLockOnTarget());
        }
    }

    public void NotifyGamepadInput()
    {
        if (Gamepad.current == null)
        {
            return;
        }

        isUsingGamepad = true;

        if (isGamepadLockOnEnabled && !IsValidLockOnTarget(lockedTarget))
        {
            SetLockedTarget(FindBestLockOnTarget());
        }
    }

    public void NotifyKeyboardMouseInput()
    {
        isUsingGamepad = false;
        SetLockedTarget(null);
    }

    private void RotateTowardsLockedTarget()
    {
        if (!TryGetLockedTargetAimPoint(out Vector3 aimPoint))
        {
            return;
        }

        Vector3 cameraPosition = localPlayerCamera != null
            ? localPlayerCamera.transform.position
            : transform.position;
        Vector3 directionToTarget = aimPoint - cameraPosition;
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(directionToTarget, Vector3.up);

        if (horizontalDirection.sqrMagnitude > Mathf.Epsilon)
        {
            Quaternion targetRotation = Quaternion.LookRotation(horizontalDirection.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                lockOnTurnSpeed * Time.deltaTime);
        }

        if (localPlayerCamera == null)
        {
            return;
        }

        float horizontalDistance = horizontalDirection.magnitude;
        float desiredPitch = -Mathf.Atan2(directionToTarget.y, horizontalDistance) * Mathf.Rad2Deg;
        cameraPitch = Mathf.MoveTowardsAngle(
            cameraPitch,
            Mathf.Clamp(desiredPitch, -maxLookAngle, maxLookAngle),
            lockOnTurnSpeed * Time.deltaTime);
        localPlayerCamera.transform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    private void SwitchLockedTarget(int direction)
    {
        if (!IsValidLockOnTarget(lockedTarget))
        {
            SetLockedTarget(FindBestLockOnTarget());
            return;
        }

        Vector3 origin = localPlayerCamera != null
            ? localPlayerCamera.transform.position
            : transform.position;
        Vector3 currentDirection = Vector3.ProjectOnPlane(
            lockedTarget.transform.position - origin,
            Vector3.up);

        if (currentDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            SetLockedTarget(FindBestLockOnTarget());
            return;
        }

        WorldMonster nextTarget = null;
        float smallestAngle = float.PositiveInfinity;

        foreach (WorldMonster candidate in UnityEngine.Object.FindObjectsByType<WorldMonster>(
                     FindObjectsSortMode.None))
        {
            if (!IsValidLockOnTarget(candidate) || candidate == lockedTarget)
            {
                continue;
            }

            Vector3 candidateDirection = Vector3.ProjectOnPlane(
                candidate.transform.position - origin,
                Vector3.up);

            if (candidateDirection.sqrMagnitude <= Mathf.Epsilon)
            {
                continue;
            }

            float angle = Vector3.SignedAngle(
                currentDirection,
                candidateDirection,
                Vector3.up);
            float directionalAngle = direction > 0
                ? (angle > 0f ? angle : angle + 360f)
                : (angle < 0f ? -angle : 360f - angle);

            if (directionalAngle < smallestAngle)
            {
                smallestAngle = directionalAngle;
                nextTarget = candidate;
            }
        }

        if (nextTarget != null)
        {
            SetLockedTarget(nextTarget);
        }
    }

    private WorldMonster FindBestLockOnTarget()
    {
        WorldMonster closestTarget = null;
        float closestDistanceSquared = float.PositiveInfinity;

        foreach (WorldMonster candidate in UnityEngine.Object.FindObjectsByType<WorldMonster>(
                     FindObjectsSortMode.None))
        {
            if (!IsValidLockOnTarget(candidate))
            {
                continue;
            }

            float distanceSquared = (candidate.transform.position - transform.position).sqrMagnitude;

            if (distanceSquared < closestDistanceSquared)
            {
                closestDistanceSquared = distanceSquared;
                closestTarget = candidate;
            }
        }

        return closestTarget;
    }

    private bool IsValidLockOnTarget(WorldMonster target)
    {
        return target != null && target.isActiveAndEnabled && target.IsAlive && !target.IsDying &&
            (target.transform.position - transform.position).sqrMagnitude <=
            lockOnMaximumDistance * lockOnMaximumDistance;
    }

    private bool IsControllerLockOnActive =>
        isUsingGamepad &&
        isGamepadLockOnEnabled &&
        Gamepad.current != null &&
        IsValidLockOnTarget(lockedTarget);

    private void UpdateInputMode()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        bool usedKeyboard = keyboard != null && keyboard.anyKey.wasPressedThisFrame;
        bool usedMouse = (mobileControls == null || !mobileControls.IsActive) && mouse != null &&
            (mouse.leftButton.wasPressedThisFrame ||
             mouse.rightButton.wasPressedThisFrame ||
             mouse.middleButton.wasPressedThisFrame ||
             mouse.delta.ReadValue().sqrMagnitude > Mathf.Epsilon);

        if (usedKeyboard || usedMouse)
        {
            NotifyKeyboardMouseInput();
        }
    }

    private void SetLockedTarget(WorldMonster target)
    {
        lockedTarget = target;
    }

    private void UpdateLockOnIndicator()
    {
        if (!photonView.IsMine || !HasLockedTarget)
        {
            lockOnIndicator?.SetTarget(null, null);
            return;
        }

        if (lockOnIndicator == null)
        {
            lockOnIndicator = new EnemyLockOnIndicator();
        }

        lockOnIndicator.SetTarget(lockedTarget, localPlayerCamera);
    }

    private Vector2 GetGamepadStickInput(Vector2 stickInput)
    {
        return stickInput.sqrMagnitude >= gamepadStickDeadzone * gamepadStickDeadzone
            ? stickInput
            : Vector2.zero;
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
        lockOnIndicator?.Dispose();

        if (photonView != null && photonView.IsMine)
        {
            AudioManager.StopLoopingSound(AudioCue.WormMovement);
        }
    }
}

public sealed class EnemyLockOnIndicator
{
    private const float MinimumSize = 0.8f;
    private const float MaximumSize = 2.4f;
    private const float LineWidth = 0.04f;
    private static readonly Vector3[][] CornerPoints =
    {
        new[]
        {
            new Vector3(-0.5f, 0.22f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(-0.22f, 0.5f, 0f)
        },
        new[]
        {
            new Vector3(0.22f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.22f, 0f)
        },
        new[]
        {
            new Vector3(0.5f, -0.22f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.22f, -0.5f, 0f)
        },
        new[]
        {
            new Vector3(-0.22f, -0.5f, 0f),
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(-0.5f, -0.22f, 0f)
        }
    };

    private readonly GameObject indicatorObject;
    private readonly Material indicatorMaterial;

    public EnemyLockOnIndicator()
    {
        indicatorObject = new GameObject("EnemyLockOnIndicator");
        indicatorMaterial = CreateIndicatorMaterial();

        for (int cornerIndex = 0; cornerIndex < CornerPoints.Length; cornerIndex++)
        {
            GameObject cornerObject = new GameObject($"Corner_{cornerIndex}");
            cornerObject.transform.SetParent(indicatorObject.transform, false);

            LineRenderer lineRenderer = cornerObject.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = false;
            lineRenderer.positionCount = CornerPoints[cornerIndex].Length;
            lineRenderer.startWidth = LineWidth;
            lineRenderer.endWidth = LineWidth;
            lineRenderer.startColor = new Color(0.12f, 0.9f, 1f, 1f);
            lineRenderer.endColor = new Color(0.12f, 0.9f, 1f, 1f);
            lineRenderer.alignment = LineAlignment.TransformZ;
            lineRenderer.numCapVertices = 2;
            lineRenderer.numCornerVertices = 2;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;
            lineRenderer.sortingOrder = 100;

            if (indicatorMaterial != null)
            {
                lineRenderer.material = indicatorMaterial;
            }

            lineRenderer.SetPositions(CornerPoints[cornerIndex]);
        }

        indicatorObject.SetActive(false);
    }

    public void SetTarget(WorldMonster target, Camera viewerCamera)
    {
        if (target == null)
        {
            indicatorObject.SetActive(false);
            return;
        }

        Bounds targetBounds = GetTargetBounds(target);
        Vector3 targetCenter = targetBounds.center;
        float targetSize = Mathf.Clamp(
            Mathf.Max(targetBounds.size.x, targetBounds.size.y, targetBounds.size.z) * 0.8f,
            MinimumSize,
            MaximumSize);
        Camera resolvedCamera = viewerCamera != null ? viewerCamera : Camera.main;
        Vector3 directionToCamera = resolvedCamera != null
            ? resolvedCamera.transform.position - targetCenter
            : Vector3.forward;

        if (directionToCamera.sqrMagnitude <= Mathf.Epsilon)
        {
            directionToCamera = Vector3.forward;
        }

        directionToCamera.Normalize();
        Vector3 upDirection = Mathf.Abs(Vector3.Dot(directionToCamera, Vector3.up)) > 0.99f
            ? Vector3.forward
            : Vector3.up;
        indicatorObject.transform.SetPositionAndRotation(
            targetCenter + (directionToCamera * Mathf.Max(0.03f, targetSize * 0.04f)),
            Quaternion.LookRotation(directionToCamera, upDirection));
        indicatorObject.transform.localScale = Vector3.one * targetSize;
        indicatorObject.SetActive(true);
    }

    public void Dispose()
    {
        if (indicatorObject != null)
        {
            Object.Destroy(indicatorObject);
        }

        if (indicatorMaterial != null)
        {
            Object.Destroy(indicatorMaterial);
        }
    }

    private static Bounds GetTargetBounds(WorldMonster target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(target.transform.position, Vector3.one);
        bool hasRenderer = false;

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (hasRenderer)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            else
            {
                bounds = renderer.bounds;
                hasRenderer = true;
            }
        }

        return bounds;
    }

    private static Material CreateIndicatorMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");

        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        }

        return shader != null ? new Material(shader) : null;
    }
}
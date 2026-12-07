using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class ThirdPersonCamera : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField, Min(0.01f)] private float sensitivity = 0.12f;
    [SerializeField, Min(0.5f)] private float distance = 4f;
    [SerializeField] private float targetHeight = 1.4f;
    [SerializeField, Range(-80f, 80f)] private float minPitch = -35f;
    [SerializeField, Range(-80f, 80f)] private float maxPitch = 70f;
    [SerializeField, Range(-80f, 80f)] private float pitch = 20f;

    [Header("Follow")]
    [SerializeField, Min(0f)] private float horizontalDamping = 0.2f;
    [SerializeField, Min(0f)] private float verticalDamping = 0.35f;
    [SerializeField, Min(0f)] private float obstacleReturnDamping = 0.3f;

    [Header("Auto Align")]
    [SerializeField, Min(0f)] private float autoAlignDelay = 1.5f;
    [SerializeField, Min(0f)] private float autoAlignSpeed = 1.5f;
    [SerializeField, Min(0f)] private float autoAlignMinSpeed = 0.5f;
    [SerializeField, Range(0f, 180f)] private float autoAlignMaxAngle = 135f;

    [Header("Look Up")]
    [SerializeField, Min(0.5f)] private float lookUpDistance = 2f;

    [Header("Zoom")]
    [SerializeField, Min(0.5f)] private float minDistance = 2.5f;
    [SerializeField, Min(0.5f)] private float maxDistance = 8f;
    [SerializeField, Min(0.05f)] private float zoomStep = 0.6f;
    [SerializeField, Min(0.1f)] private float zoomSmoothing = 10f;

    [Header("Idle Return")]
    [SerializeField, Min(0f)] private float idleReturnDelay = 4f;
    [SerializeField, Min(0.1f)] private float idleReturnSpeed = 1.2f;

    [Header("Obstacle")]
    [SerializeField] private LayerMask obstacleMask = ~0;
    [SerializeField, Min(0f)] private float obstacleRadius = 0.25f;
    [SerializeField, Min(0.1f)] private float minObstacleDistance = 0.5f;

    private const float ScrollNotch = 120f;
    private const float MouseIdleThreshold = 0.5f;

    private float yaw;
    private float defaultDistance;
    private float defaultPitch;
    private float targetDistance;
    private float lastCameraInputTime;
    private Vector3 lastTargetPosition;
    private Vector3 followPosition;
    private Vector3 followVelocity;
    private float currentDistance;
    private float obstacleVelocity;
    private bool skipMouseDelta;
    private bool isCursorFreedByAlt;

    private void Awake()
    {
        if (target == null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                target = player.transform;
            }
        }
        yaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
        defaultDistance = distance;
        defaultPitch = pitch;
        targetDistance = distance;
        currentDistance = distance;
        lastCameraInputTime = Time.unscaledTime;
        if (target != null)
        {
            lastTargetPosition = target.position;
            followPosition = target.position;
        }
    }

    private void OnEnable()
    {
        SetCursorLocked(true);
    }

    private void OnDisable()
    {
        SetCursorLocked(false);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            SetCursorLocked(false);
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (mouse == null || ChatUI.IsTyping || RoomLobbyUI.IsOpen)
        {
            return;
        }

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            isCursorFreedByAlt = false;
            SetCursorLocked(false);
            return;
        }

        if (UpdateAltCursor(keyboard))
        {
            return;
        }

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            bool isOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (mouse.leftButton.wasPressedThisFrame && !isOverUI)
            {
                SetCursorLocked(true);
            }
            return;
        }

        if (skipMouseDelta)
        {
            skipMouseDelta = false;
            return;
        }

        Vector2 delta = mouse.delta.ReadValue();
        if (delta.sqrMagnitude > MouseIdleThreshold * MouseIdleThreshold)
        {
            lastCameraInputTime = Time.unscaledTime;
        }
        yaw = Mathf.Repeat(yaw + delta.x * sensitivity, 360f);
        pitch = Mathf.Clamp(pitch - delta.y * sensitivity, minPitch, maxPitch);
        UpdateZoom(mouse);
        UpdateAutoAlign();
        UpdateIdleReturn();
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        Vector3 targetPosition = target.position;
        followPosition.x = Follow(followPosition.x, targetPosition.x, ref followVelocity.x, horizontalDamping);
        followPosition.y = Follow(followPosition.y, targetPosition.y, ref followVelocity.y, verticalDamping);
        followPosition.z = Follow(followPosition.z, targetPosition.z, ref followVelocity.z, horizontalDamping);

        Vector3 pivot = followPosition + Vector3.up * targetHeight;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 back = rotation * Vector3.back;
        float wantedDistance = GetPitchAdjustedDistance();
        float allowedDistance = GetObstacleDistance(pivot, back, wantedDistance);

        if (allowedDistance < currentDistance)
        {
            currentDistance = allowedDistance;
            obstacleVelocity = 0f;
        }
        else
        {
            currentDistance = Follow(currentDistance, allowedDistance, ref obstacleVelocity, obstacleReturnDamping);
        }

        transform.position = pivot + back * currentDistance;
        transform.rotation = rotation;
    }

    private static float Follow(float current, float wanted, ref float velocity, float damping)
    {
        if (damping <= 0f)
        {
            velocity = 0f;
            return wanted;
        }
        return Mathf.SmoothDamp(current, wanted, ref velocity, damping);
    }

    private float GetObstacleDistance(Vector3 pivot, Vector3 direction, float wanted)
    {
        float allowed = wanted;
        RaycastHit[] hits = Physics.SphereCastAll(pivot, obstacleRadius, direction, wanted, obstacleMask, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == target || hit.transform.IsChildOf(target) || hit.distance <= 0f)
            {
                continue;
            }
            allowed = Mathf.Min(allowed, hit.distance);
        }
        return Mathf.Max(minObstacleDistance, allowed);
    }

    private void UpdateAutoAlign()
    {
        if (target == null)
        {
            return;
        }

        Vector3 targetPosition = target.position;
        Vector3 moveDelta = Vector3.ProjectOnPlane(targetPosition - lastTargetPosition, Vector3.up);
        lastTargetPosition = targetPosition;

        bool isAlignEnabled = autoAlignSpeed > 0f && Time.deltaTime > 0f;
        bool isWaitingAfterInput = Time.unscaledTime - lastCameraInputTime < autoAlignDelay;
        if (!isAlignEnabled || isWaitingAfterInput)
        {
            return;
        }

        float speed = moveDelta.magnitude / Time.deltaTime;
        if (speed < autoAlignMinSpeed)
        {
            return;
        }

        float moveYaw = Mathf.Atan2(moveDelta.x, moveDelta.z) * Mathf.Rad2Deg;
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, moveYaw)) > autoAlignMaxAngle)
        {
            return;
        }

        yaw = Mathf.LerpAngle(yaw, moveYaw, 1f - Mathf.Exp(-autoAlignSpeed * Time.deltaTime));
    }

    private void UpdateZoom(Mouse mouse)
    {
        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            lastCameraInputTime = Time.unscaledTime;
            float notches = Mathf.Abs(scroll) >= ScrollNotch ? scroll / ScrollNotch : Mathf.Sign(scroll);
            targetDistance = Mathf.Clamp(targetDistance - notches * zoomStep, minDistance, maxDistance);
        }
        distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-zoomSmoothing * Time.deltaTime));
    }

    private void UpdateIdleReturn()
    {
        if (idleReturnDelay <= 0f || Time.unscaledTime - lastCameraInputTime < idleReturnDelay)
        {
            return;
        }
        float blend = 1f - Mathf.Exp(-idleReturnSpeed * Time.deltaTime);
        pitch = Mathf.Lerp(pitch, defaultPitch, blend);
        targetDistance = Mathf.Lerp(targetDistance, defaultDistance, blend);
        if (target != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.001f)
            {
                float behindYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                yaw = Mathf.LerpAngle(yaw, behindYaw, blend);
            }
        }
    }

    private bool UpdateAltCursor(Keyboard keyboard)
    {
        bool isAltHeld = keyboard != null && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed);
        if (isAltHeld)
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                SetCursorLocked(false);
                isCursorFreedByAlt = true;
            }
            return isCursorFreedByAlt;
        }

        if (!isCursorFreedByAlt)
        {
            return false;
        }

        isCursorFreedByAlt = false;
        SetCursorLocked(true);
        return true;
    }

    private float GetPitchAdjustedDistance()
    {
        if (pitch >= 0f || minPitch >= 0f)
        {
            return distance;
        }
        float lookUpAmount = Mathf.InverseLerp(0f, minPitch, pitch);
        return Mathf.Lerp(distance, Mathf.Min(distance, lookUpDistance), lookUpAmount);
    }

    private void OnValidate()
    {
        maxPitch = Mathf.Max(minPitch, maxPitch);
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        maxDistance = Mathf.Max(minDistance, maxDistance);
        lookUpDistance = Mathf.Min(lookUpDistance, maxDistance);
    }

    private void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        skipMouseDelta = true;
    }
}

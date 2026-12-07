using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [SerializeField] private Transform cameraTransform;
    [SerializeField, Min(0f)] private float moveSpeed = 4.5f;
    [SerializeField, Min(1f)] private float sprintMultiplier = 1.8f;
    [SerializeField, Range(0f, 0.3f)] private float turnSmoothTime = 0.07f;
    [SerializeField, Min(0f)] private float gravity = 20f;
    [SerializeField, Min(0f)] private float jumpHeight = 1.2f;
    [SerializeField] private float respawnY = -20f;

    private CharacterController controller;
    private float verticalSpeed;
    private float turnVelocity;
    private Vector3 spawnPosition;

    public bool IsGrounded => controller.isGrounded;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }
        spawnPosition = transform.position;
    }

    private void Update()
    {
        Vector2 input = Vector2.zero;
        bool isSprint = false;
        bool isJump = false;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && !ChatUI.IsTyping && !RoomLobbyUI.IsOpen)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            isSprint = keyboard.leftShiftKey.isPressed;
            isJump = keyboard.spaceKey.wasPressedThisFrame;
        }

        Vector3 horizontal = Vector3.zero;
        if (input.sqrMagnitude > 0.001f)
        {
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (cameraTransform != null)
            {
                forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            }
            Vector3 direction = (forward * input.y + right * input.x).normalized;

            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float yaw = turnSmoothTime > 0f
                ? Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref turnVelocity, turnSmoothTime)
                : targetYaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            horizontal = direction * moveSpeed * (isSprint ? sprintMultiplier : 1f);
        }

        if (controller.isGrounded)
        {
            if (verticalSpeed < 0f)
            {
                verticalSpeed = -2f;
            }
            if (isJump)
            {
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
            }
        }
        verticalSpeed -= gravity * Time.deltaTime;

        controller.Move((horizontal + Vector3.up * verticalSpeed) * Time.deltaTime);

        if (transform.position.y < respawnY)
        {
            controller.enabled = false;
            transform.position = spawnPosition;
            controller.enabled = true;
            verticalSpeed = 0f;
        }
    }
}

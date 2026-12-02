using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovementScript : NetworkBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float gravity = 9.81f;

    [Header("References")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private PlayerInput playerInput;

    private CharacterController characterController;
    private Vector2 movementInput;
    private Vector3 playerVelocity;
    private Vector3 moveDirection;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
    }

    public override void OnNetworkSpawn()
    {
        // Only the owner simulates; everyone else just follows NetworkTransform
        characterController.enabled = IsOwner;
        playerInput.enabled = IsOwner;
        enabled = IsOwner; // stops Update() on remote copies
    }

    private static readonly Vector3[] spawnCenters =
{
    new(0f, 0f, 50f), new(0f, 0f, -50f), new(50f, 0f, 0f), new(-50f, 0f, 0f)
};

    [Rpc(SendTo.Owner)]
    public void SpawnAtSlotRpc(int slot)
    {
        Vector3 pos = spawnCenters[slot % spawnCenters.Length]
                      + new Vector3(Random.Range(-5f, 5f), 2f, Random.Range(-5f, 5f));

        characterController.enabled = false;
        transform.position = pos;
        GetComponent<NetworkTransform>().Teleport(pos, transform.rotation, transform.localScale);
        characterController.enabled = true;
    }

    private void Update()
    {
        playerVelocity = characterController.velocity;
        CalculateMoveDirection();
        playerVelocity.x = moveDirection.x * walkSpeed;
        playerVelocity.z = moveDirection.z * walkSpeed;
        if (!characterController.isGrounded) playerVelocity.y -= gravity * Time.deltaTime;
        characterController.Move(playerVelocity * Time.deltaTime);
    }

    private void CalculateMoveDirection()
    {
        Vector3 forward = cameraTransform.forward;
        Vector3 right = cameraTransform.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        moveDirection = (forward * movementInput.y + right * movementInput.x).normalized;

        if (movementInput != Vector2.zero)
            transform.rotation = Quaternion.LookRotation(forward);
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        movementInput = context.ReadValue<Vector2>();
    }
}
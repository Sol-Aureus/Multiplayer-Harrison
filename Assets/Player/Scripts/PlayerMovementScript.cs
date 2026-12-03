using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovementScript : NetworkBehaviour
{
    [Header("Settings")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float gravity = 9.81f;
    [SerializeField] private float jumpVelocity = 18f;
    [SerializeField] private float aimRange = 500f;
    [Header("References")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private Transform playerReticle; // client-side decal
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private GameObject mesh;
    [SerializeField] private Material[] playerColors;

    public NetworkVariable<bool> isAlive = new(
    true, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private CharacterController characterController;
    private Vector2 movementInput;
    private float verticalVelocity;
    private Vector3 moveDirection;
    private Vector3 aimPoint;

    private float fireBuffer = 0.2f;
    private float fireBufferTimer = 0f;
    private float coyoteTime = 0.2f;
    private float coyoteTimer = 0f;
    private float jumpBuffer = 0.2f;
    private float jumpBufferTimer = 0f;

    private bool canPlay = false;

    public NetworkVariable<int> colorSlot = new(
    -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public override void OnNetworkSpawn()
    {
        characterController.enabled = IsOwner;
        playerInput.enabled = IsOwner;
        enabled = IsOwner;
        playerReticle.gameObject.SetActive(IsOwner);

        isAlive.OnValueChanged += OnAliveChanged;
        colorSlot.OnValueChanged += OnColorChanged;
        ApplyAlive(isAlive.Value);
        ApplyColor(colorSlot.Value);
    }

    public override void OnNetworkDespawn()
    {
        isAlive.OnValueChanged -= OnAliveChanged;
        colorSlot.OnValueChanged -= OnColorChanged;
    }

    private void OnColorChanged(int previous, int next) => ApplyColor(next);

    private void ApplyColor(int slot)
    {
        if (slot < 0) return; // not assigned yet

        if (playerColors.Length == 0)
        {
            Debug.LogWarning("playerColors is empty on the player prefab");
            return;
        }

        Renderer r = mesh.GetComponent<Renderer>();
        if (r == null)
        {
            Debug.LogWarning("mesh has no Renderer on its own object");
            return;
        }

        r.material = playerColors[slot % playerColors.Length];
    }

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
    }

    private static readonly Vector3[] spawnCenters =
{
    new(0f, 200f, 200f), new(0f, 200f, -200f), new(200f, 200f, 0f), new(-200f, 200f, 0f)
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

        verticalVelocity = 0f;
        canPlay = true;
    }

    private void OnAliveChanged(bool previous, bool now) => ApplyAlive(now);

    // Runs on every machine
    private void ApplyAlive(bool alive)
    {
        mesh.SetActive(alive);
        if (alive || !IsOwner) return;

        // Owner only: this machine has authority over the transform
        canPlay = false;
        characterController.enabled = false;
        Vector3 pos = new Vector3(0f, 200f, 0f);
        transform.position = pos;
        GetComponent<NetworkTransform>().Teleport(pos, transform.rotation, transform.localScale);
    }

    // Server only
    public void Eliminate()
    {
        if (!IsServer || !isAlive.Value) return;
        isAlive.Value = false;
    }

    public void SetCanPlay(bool value) => canPlay = value;

    private void Update()
    {
        if (!IsOwner || !canPlay) return;

        CalculateMoveDirection();

        if (characterController.isGrounded)
        {
            coyoteTimer = coyoteTime;
            if (verticalVelocity < 0f) verticalVelocity = -2f; // keeps the controller pressed into the floor
        }
        else
        {
            coyoteTimer -= Time.deltaTime;
            verticalVelocity -= gravity * Time.deltaTime;
        }

        jumpBufferTimer -= Time.deltaTime;

        if (jumpBufferTimer > 0f && coyoteTimer > 0f)
        {
            verticalVelocity = jumpVelocity;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
        }

        Vector3 velocity = new Vector3(moveDirection.x * walkSpeed, verticalVelocity, moveDirection.z * walkSpeed);
        characterController.Move(velocity * Time.deltaTime);

        // Bonking a ceiling should stop the upward motion
        if ((characterController.collisionFlags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        // In Update (already owner-gated):
        if (Physics.Raycast(cameraTransform.position, cameraTransform.forward, out var hit, aimRange, groundMask))
        {
            aimPoint = hit.point;
        }
        else
        {
            Vector3 end = cameraTransform.position + cameraTransform.forward * aimRange;

            Vector3 top = new Vector3(end.x, aimRange, end.z);
            aimPoint = Physics.Raycast(top, Vector3.down, out var down, aimRange * 2f, groundMask)
                ? down.point
                : new Vector3(end.x, 0f, end.z);
        }

        playerReticle.position = aimPoint;
        if (StrikeController.Local != null) StrikeController.Local.SetAim(aimPoint);

        if (fireBufferTimer > 0f && StrikeController.Local != null)
        {
            StrikeController.Local.TryFire();
            fireBufferTimer = 0f;
        }
        else
        {
            fireBufferTimer -= Time.deltaTime;
        }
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

    // Hook the Fire action's Unity Event to this:
    public void OnFire(InputAction.CallbackContext ctx)
    {
        if (ctx.performed && canPlay)
        {
            fireBufferTimer = fireBuffer;
        }
    }

    public void OnJump(InputAction.CallbackContext ctx)
    {
        if (ctx.performed)
        {
            jumpBufferTimer = jumpBuffer;
        }
    }
}
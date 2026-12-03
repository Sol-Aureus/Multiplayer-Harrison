using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

public class StrikeController : NetworkBehaviour
{
    public enum StrikeState : byte { Idle, Charging, Firing, Cooldown }

    public static StrikeController Local { get; private set; }

    [Header("References")]
    [SerializeField] private Transform target;          // decal / laser reticle
    [SerializeField] private Transform cannon;          // aims at target
    [SerializeField] private Transform muzzle;      // beam origin (use cannon if you don't have one)
    [SerializeField] private GameObject chargeParticles;
    [SerializeField] private GameObject beams;
    [SerializeField] private GameObject impactParticles;
    [SerializeField] private Transform returnPoint;

    [Header("Timing")]
    [SerializeField] private float chargeTime = 1f;
    [SerializeField] private float beamTime = 3f;       // charge + beam = 3s total
    [SerializeField] private float cooldownTime = 2f;   // server only, not replicated
    [SerializeField] private float hitGrace = 0.15f;    // see notes

    [Header("Tracking")]
    [SerializeField] private float trackSpeed = 48f;

    [Header("Hit")]
    [SerializeField] private float beamRadius = 8f;
    [SerializeField] private LayerMask playerMask;
    [SerializeField] private LayerMask groundMask;

    // Replicated: server writes, everyone reads
    private readonly NetworkVariable<StrikeState> state = new();
    private readonly NetworkVariable<Vector3> targetPos = new();
    private readonly HashSet<NetworkObject> alreadyHit = new(); // add: using System.Collections.Generic;

    // Server only
    private Vector3 serverTarget, latestAim;
    private double chargeEnd, strikeEnd, cooldownEnd;
    private readonly Collider[] hitBuffer = new Collider[8];

    // Owner only
    private Vector3 currentAim;
    private bool hasAim;
    private float nextSend;

    // Visuals
    private bool snapPending;

    public override void OnNetworkSpawn()
    {
        if (IsOwner) Local = this;
        state.OnValueChanged += OnStateChanged;
        snapPending = true;
        state.Value = StrikeState.Cooldown;
        double now = NetworkManager.ServerTime.Time;
        cooldownEnd = now + cooldownTime * 2;
        ApplyState(state.Value); // covers late joiners
    }

    public override void OnNetworkDespawn()
    {
        state.OnValueChanged -= OnStateChanged;
        if (Local == this) Local = null;
    }

    private void OnStateChanged(StrikeState prev, StrikeState next) => ApplyState(next);

    // Switches things on/off. Runs on every machine.
    private void ApplyState(StrikeState s)
    {
        target.gameObject.SetActive(s != StrikeState.Idle && s != StrikeState.Cooldown);

        if (s == StrikeState.Firing)
        {
            beams.SetActive(true);
            impactParticles.SetActive(true);
        }
        else
        {
            beams.SetActive(false);
            impactParticles.SetActive(false);
        }

        if (s == StrikeState.Idle || s == StrikeState.Cooldown)
            chargeParticles.SetActive(false);
        else
            chargeParticles.SetActive(true);

        if (s == StrikeState.Charging) snapPending = true; // teleport the reticle
    }

    // ---- Called by the player script (owner only) ----
    public void SetAim(Vector3 point) { currentAim = point; hasAim = true; }

    public void TryFire()
    {
        if (hasAim && state.Value == StrikeState.Idle) FireRpc(currentAim);
    }

    // ---- Owner → server ----
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void FireRpc(Vector3 point)
    {
        if (state.Value != StrikeState.Idle) return;

        alreadyHit.Clear();


        serverTarget = latestAim = point; // clamp to arena bounds here
        targetPos.Value = point;

        double now = NetworkManager.ServerTime.Time;
        chargeEnd = now + chargeTime;
        strikeEnd = chargeEnd + beamTime;
        cooldownEnd = strikeEnd + cooldownTime;

        state.Value = StrikeState.Charging;
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
    private void AimRpc(Vector3 point)
    {
        latestAim = point; // clamp here too
    }

    // ---- Server simulation ----
    private void FixedUpdate()
    {
        if (!IsServer || state.Value == StrikeState.Idle) return;

        double now = NetworkManager.ServerTime.Time;

        // Tracking runs through both phases
        serverTarget = Vector3.MoveTowards(serverTarget, latestAim, trackSpeed * Time.fixedDeltaTime);
        targetPos.Value = serverTarget;

        if (state.Value == StrikeState.Charging && now >= chargeEnd)
            state.Value = StrikeState.Firing;

        if (state.Value == StrikeState.Firing)
        {
            if (now >= strikeEnd) state.Value = StrikeState.Cooldown;
            if (now >= chargeEnd + hitGrace) CheckHits();
        }
        
        if (state.Value == StrikeState.Cooldown && now >= cooldownEnd)
            state.Value = StrikeState.Idle;
    }

    private void CheckHits()
    {
        int count = Physics.OverlapCapsuleNonAlloc(
            muzzle.position, serverTarget, beamRadius,
            hitBuffer, playerMask, QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            NetworkObject player = hitBuffer[i].GetComponentInParent<NetworkObject>();
            if (player == null) continue;
            if (player.OwnerClientId == OwnerClientId) continue; // skip the ship owner's own player
            if (!alreadyHit.Add(player)) continue;               // skip anyone already hit this strike
            OnPlayerHit(player);
        }
    }

    private void OnPlayerHit(NetworkObject player)
    {
        var movement = player.GetComponentInChildren<PlayerMovementScript>();
        if (movement == null || !movement.isAlive.Value) return;

        movement.Eliminate();
        FindObjectsByType<MenuScript>()[0].CheckForWinner();
    }

    // ---- Owner stream + visuals ----
    private void Update()
    {
        if (!IsSpawned || state.Value == StrikeState.Idle) return;

        if (state.Value == StrikeState.Cooldown)
        {
            target.position = Vector3.Lerp(target.position, returnPoint.position, 1 - Mathf.Exp(-cooldownTime * Time.deltaTime));
            return;
        }

        if (IsOwner && hasAim && Time.time >= nextSend)
        {
            nextSend = Time.time + 0.04f; // ~25 Hz
            AimRpc(currentAim);
        }

        Vector3 top = new Vector3(targetPos.Value.x, 1000f, targetPos.Value.z);
        Vector3 aimPoint = Physics.Raycast(top, Vector3.down, out var down, 2000f, groundMask)
            ? down.point
            : targetPos.Value;

        target.position = snapPending? targetPos.Value : Vector3.Lerp(target.position, aimPoint, 1f - Mathf.Exp(-15f * Time.deltaTime));
        snapPending = false;
    }

    private void LateUpdate()
    {
        var s = state.Value;
        if (s == StrikeState.Idle) return;

        cannon.LookAt(target);
    }
}
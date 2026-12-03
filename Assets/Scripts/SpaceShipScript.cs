using Unity.Netcode;
using UnityEngine;

public class SpaceShipScript : NetworkBehaviour
{
    [SerializeField] private float orbitSpeed = 3f; // degrees per second
    [SerializeField] private float orbitRadius = 400f;
    [SerializeField] private float orbitHeight = 300f;
    [SerializeField] private GameObject shipModel;

    [HideInInspector] public float pendingAngle; // set by the spawner, server only
    private readonly NetworkVariable<float> startAngle = new();

    public override void OnNetworkSpawn()
    {
        if (IsServer) startAngle.Value = pendingAngle;
    }

    private void Update()
    {
        if (!IsSpawned) return;

        float angle = startAngle.Value + orbitSpeed * (float)NetworkManager.ServerTime.Time;
        Quaternion orbit = Quaternion.AngleAxis(angle, Vector3.up);

        shipModel.transform.SetPositionAndRotation(
            orbit * new Vector3(orbitRadius, orbitHeight, 0f),
            orbit * Quaternion.Euler(0f, 180f, 0f)); // nose-first, assuming the model's forward is +Z
    }
}
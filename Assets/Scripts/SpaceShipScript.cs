using Unity.Netcode;
using UnityEngine;

public class SpaceShipScript : NetworkBehaviour
{
    [SerializeField] private float orbitSpeed = 3f; // degrees per second
    [SerializeField] private float orbitRadius = 400f;
    [SerializeField] private float orbitHeight = 300f;
    [SerializeField] private GameObject shipModel;

    public Renderer[] colorableRenderers;

    [SerializeField] private Material[] playerColors;
    [HideInInspector] public int pendingColor; // set by the spawner, server only
    private readonly NetworkVariable<int> colorIndex = new();

    [HideInInspector] public float pendingAngle; // set by the spawner, server only
    private readonly NetworkVariable<float> startAngle = new();

    public override void OnNetworkSpawn()
    {
        colorIndex.OnValueChanged += OnColorChanged;

        if (IsServer)
        {
            startAngle.Value = pendingAngle;
            colorIndex.Value = pendingColor;
        }

        ApplyColor(colorIndex.Value); // initial synced value doesn't fire OnValueChanged
    }

    public override void OnNetworkDespawn()
    {
        colorIndex.OnValueChanged -= OnColorChanged;
    }

    private void OnColorChanged(int previous, int next) => ApplyColor(next);

    private void ApplyColor(int index)
    {
        if (playerColors.Length == 0)
        {
            Debug.LogWarning("Ship playerColors is empty");
            return;
        }
        Material mat = playerColors[index % playerColors.Length];
        foreach (Renderer r in colorableRenderers) r.material = mat;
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
using TMPro;
using Unity.Netcode;
using UnityEngine;

public class MenuScript : NetworkBehaviour
{
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject hostPanel;
    [SerializeField] private GameObject startButton;
    [SerializeField] private GameObject joinPanel; 
    [SerializeField] private GameObject shipPrefab;

    [SerializeField] private GameObject nameHolder;
    [SerializeField] private GameObject namePrefab;

    private string lobbyCode;

    public void Host()
    {
        hostPanel.SetActive(true);
        startButton.SetActive(true);
    }

    public void Join()
    {
        joinPanel.SetActive(true);
    }

    // Hook the Start button's OnClick to this
    public void Begin()
    {
        if (!IsServer) return;

        var ids = NetworkManager.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            GameObject ship = Instantiate(shipPrefab, Vector3.zero, Quaternion.identity);
            SpaceShipScript shipScript = ship.GetComponentInChildren<SpaceShipScript>();
            shipScript.pendingAngle = 360f * i / ids.Count; // 2 players = opposite sides, 4 = every 90°
            shipScript.NetworkObject.SpawnWithOwnership(ids[i]);

            var playerObj = NetworkManager.SpawnManager.GetPlayerNetworkObject(ids[i]);
            if (playerObj == null)
            {
                Debug.LogError($"No player object for client {ids[i]}");
                continue;
            }

            PlayerMovementScript movement = playerObj.GetComponentInChildren<PlayerMovementScript>();
            if (movement == null)
            {
                Debug.LogError($"{playerObj.name} has no PlayerMovementScript");
                continue;
            }

            movement.SpawnAtSlotRpc(i);
        }

        HideMenuRpc();
    }

    private void OnEnable()
    {
        NetworkPlayerHandler.PlayersChanged += RefreshLobby;
        RefreshLobby();
    }

    private void OnDisable()
    {
        NetworkPlayerHandler.PlayersChanged -= RefreshLobby;
    }
    private bool gameStarted;

    private void RefreshLobby()
    {
        if (gameStarted) return;

        foreach (Transform child in nameHolder.transform)
            Destroy(child.gameObject);

        foreach (var p in NetworkPlayerHandler.All)
        {
            if (p == null) continue;
            var entry = Instantiate(namePrefab, nameHolder.transform);
            entry.GetComponentInChildren<TextMeshProUGUI>().text = p.playerName.Value.ToString();
        }

        // Show the lobby once there's at least one player in it
        if (NetworkPlayerHandler.All.Count > 0) ShowLobby();
    }

    private void ShowLobby()
    {
        joinPanel.SetActive(false);
        hostPanel.SetActive(true);
        startButton.SetActive(NetworkManager.Singleton.IsServer); // only the host sees Start
    }

    [Rpc(SendTo.Everyone)]
    public void HideMenuRpc()
    {
        gameStarted = true;
        mainMenuPanel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
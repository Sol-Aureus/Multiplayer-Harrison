using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class MenuScript : NetworkBehaviour
{
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject hostPanel;
    [SerializeField] private GameObject startButton;
    [SerializeField] private GameObject joinPanel; 
    [SerializeField] private GameObject shipPrefab;

    [SerializeField] private GameObject nameHolder;
    [SerializeField] private GameObject namePrefab;

    [SerializeField] private GameObject endPanel;
    [SerializeField] private TextMeshProUGUI winnerText;

    private bool gameOver; // server only

    public void CheckForWinner()
    {
        if (!IsServer || gameOver) return;

        PlayerMovementScript survivor = null;
        int alive = 0;
            foreach (var p in FindObjectsByType<PlayerMovementScript>())
        {
            if (!p.isAlive.Value) continue;
            alive++;
            survivor = p;
        }

        if (alive > 1) return;
        gameOver = true;

        string winner = ""; // empty means a draw
        if (survivor != null)
            foreach (var h in NetworkPlayerHandler.All)
                if (h.OwnerClientId == survivor.OwnerClientId)
                    winner = h.playerName.Value.ToString();

        ShowEndRpc(winner);
    }

    [Rpc(SendTo.Everyone)]
    private void ShowEndRpc(string winner)
    {
        winnerText.text = string.IsNullOrEmpty(winner) ? "Draw!" : $"{winner} wins!";
        endPanel.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        foreach (var p in FindObjectsByType<PlayerMovementScript>())
            if (p.IsOwner) p.SetCanPlay(false); // freeze the winner behind the panel
    }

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

            shipScript.pendingColor = i; // replaces the foreach over colorableRenderers
            shipScript.pendingAngle = 360f * i / ids.Count;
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

            movement.colorSlot.Value = i;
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

        if (NetworkPlayerHandler.All.Count > 1)
        {
            startButton.GetComponent<Button>().interactable = true;
            startButton.GetComponent<Image>().color = Color.white;
        }
        else
        {
            startButton.GetComponent<Button>().interactable = false;
            startButton.GetComponent<Image>().color = Color.darkGray;
        }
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
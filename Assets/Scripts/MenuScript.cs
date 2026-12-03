using Unity.Netcode;
using UnityEngine;

public class MenuScript : NetworkBehaviour
{
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject hostPanel;
    [SerializeField] private GameObject joinPanel; 
    [SerializeField] private GameObject shipPrefab;

    public void Host()
    {
        hostPanel.SetActive(true);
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

    [Rpc(SendTo.Everyone)]
    public void HideMenuRpc()
    {
        mainMenuPanel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
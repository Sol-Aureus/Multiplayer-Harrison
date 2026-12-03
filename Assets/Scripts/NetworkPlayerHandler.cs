using System.Collections.Generic;
using System;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class NetworkPlayerHandler : NetworkBehaviour
{
    public NetworkVariable<FixedString32Bytes> playerName = new(
        "", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public TextMeshPro nameDisplay;
    public static readonly List<NetworkPlayerHandler> All = new();
    public static event Action PlayersChanged;

    public override void OnNetworkSpawn()
    {
        playerName.OnValueChanged += OnNameChanged;
        nameDisplay.text = playerName.Value.ToString();

        if (IsLocalPlayer)
        {
            string chosen = PlayerNamingScript.thisPlayerName;
            if (string.IsNullOrWhiteSpace(chosen)) chosen = "Player " + OwnerClientId;
            playerName.Value = chosen;
        }

        All.Add(this);
        PlayersChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        playerName.OnValueChanged -= OnNameChanged;
        All.Remove(this);
        PlayersChanged?.Invoke();
    }

    private void OnNameChanged(FixedString32Bytes oldValue, FixedString32Bytes newValue)
    {
        nameDisplay.text = newValue.ToString();
        PlayersChanged?.Invoke();
    }
}
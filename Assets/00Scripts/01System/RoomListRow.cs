using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class RoomListRow : MonoBehaviour
{
    [SerializeField] private TMP_Text roomNameText;
    [SerializeField] private TMP_Text playerCountText;
    [SerializeField] private Button joinRoomButton;

    private NetworkLauncher networkLauncher;
    private string roomName;
    private bool canJoinRoom;

    private void Awake()
    {
        if (joinRoomButton != null)
        {
            joinRoomButton.onClick.AddListener(JoinAssignedRoom);
        }
    }

    public void SetRoom(RoomInfo roomInfo, NetworkLauncher launcher)
    {
        networkLauncher = launcher;
        roomName = roomInfo.Name;
        canJoinRoom = roomInfo.IsOpen &&
            (roomInfo.MaxPlayers <= 0 || roomInfo.PlayerCount < roomInfo.MaxPlayers);

        if (roomNameText != null)
        {
            roomNameText.text = roomInfo.Name;
        }

        if (playerCountText != null)
        {
            playerCountText.text = $"{roomInfo.PlayerCount} / {roomInfo.MaxPlayers}";
        }

        if (joinRoomButton != null)
        {
            joinRoomButton.interactable = canJoinRoom;
        }

        gameObject.SetActive(true);
    }

    public void Clear()
    {
        networkLauncher = null;
        roomName = string.Empty;
        canJoinRoom = false;

        if (joinRoomButton != null)
        {
            joinRoomButton.interactable = false;
        }

        gameObject.SetActive(false);
    }

    public void SetJoinButtonInteractable(bool interactable)
    {
        if (joinRoomButton != null)
        {
            joinRoomButton.interactable = interactable && canJoinRoom;
        }
    }

    private void JoinAssignedRoom()
    {
        if (!canJoinRoom || networkLauncher == null || string.IsNullOrWhiteSpace(roomName))
        {
            return;
        }

        networkLauncher.JoinListedRoom(roomName);
    }
}
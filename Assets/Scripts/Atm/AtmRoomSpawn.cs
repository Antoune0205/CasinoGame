using System.Collections;
using UnityEngine;

// In the ATM room: puts the player on this point (in front of the keypad) when the room loads.
public class AtmRoomSpawn : MonoBehaviour
{
    // Desktop test mode only: how far the camera looks down at spawn (degrees),
    // so the keypad and the screen are both visible. Has no effect in VR (the headset decides).
    [SerializeField] private float desktopPitch = 25f;
    public float DesktopPitch => desktopPitch;

    private IEnumerator Start()
    {
        yield return null;   // let the VR rig / locomotor start first
        AtmTravel.MovePlayer(transform.position, transform.rotation);
    }
}

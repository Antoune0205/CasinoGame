using System.Collections;
using UnityEngine;

// Placed on each ATM in the casino.
// Poke button -> Enter(): loads the ATM room.
// On the way back, the player is placed on "returnPoint" (in front of this ATM).
public class AtmEntrance : MonoBehaviour
{
    [SerializeField] private string atmId;          // unique per ATM (filled in automatically)
    [SerializeField] private Transform returnPoint; // where the player reappears (can be moved in the scene)

    [ContextMenu("Enter")]
    public void Enter()
    {
        AtmTravel.EnterAtm(atmId);
    }

    private IEnumerator Start()
    {
        // The player is coming back through THIS ATM -> place them in front of it.
        if (string.IsNullOrEmpty(atmId) || AtmTravel.ReturnAtmId != atmId) yield break;
        AtmTravel.ClearReturn();
        yield return null;   // let the VR rig / locomotor start first
        Transform p = returnPoint != null ? returnPoint : transform;
        AtmTravel.MovePlayer(p.position, p.rotation);
    }
}

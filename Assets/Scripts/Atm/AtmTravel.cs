using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.SceneManagement;

// Travel between the casino and the ATM room.
// Remembers which ATM was used, to bring the player back in front of it.
public static class AtmTravel
{
    public const string AtmSceneName = "ATMScene";
    private const string DefaultReturnScene = "MainScene";

    public static string ReturnAtmId { get; private set; }   // id of the ATM the player came from
    private static string returnScene;

    public static void EnterAtm(string atmId)
    {
        ReturnAtmId = atmId;
        returnScene = SceneManager.GetActiveScene().name;
        SceneManager.LoadScene(AtmSceneName);
    }

    public static void ExitAtm()
    {
        SceneManager.LoadScene(string.IsNullOrEmpty(returnScene) ? DefaultReturnScene : returnScene);
    }

    // Called by the matching AtmEntrance once the player has been placed.
    public static void ClearReturn() { ReturnAtmId = null; }

    // Moves the player (the VR rig) to a position on the floor, facing a direction.
    // Uses Meta's locomotor (proper teleport) when the rig has one, otherwise moves the rig directly.
    public static void MovePlayer(Vector3 position, Quaternion rotation)
    {
        Quaternion yaw = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
        var rig = Object.FindAnyObjectByType<OVRCameraRig>();
        Transform root = rig != null ? rig.transform : (Camera.main != null ? Camera.main.transform.root : null);
        if (root == null) { Debug.LogWarning("[ATM] Player rig not found."); return; }
        root.SetPositionAndRotation(position, yaw);

        var locomotor = Object.FindAnyObjectByType<FirstPersonLocomotor>();
        if (locomotor != null)
        {
            locomotor.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(position, yaw),
                LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.Absolute));
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { ReturnAtmId = null; returnScene = null; }
}

using UnityEngine;
using UnityEngine.SceneManagement;

// Changes scene when a button is pressed (e.g. blackjack PLAY -> scene of the seated table).
// Connect to the "When Select" of a poke button -> CasinoSceneSwitch.Load()
public class CasinoSceneSwitch : MonoBehaviour
{
    public string sceneName = "BlackjackTable";

    [ContextMenu("Load")]
    public void Load()
    {
        if (Application.CanStreamedLevelBeLoaded(sceneName)) SceneManager.LoadScene(sceneName);
        else Debug.LogError("[Casino] Scene '" + sceneName + "' is missing from the Build Settings (File > Build Profiles > Scene List).");
    }
}

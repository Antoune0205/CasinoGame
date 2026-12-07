using UnityEngine;
using UnityEngine.SceneManagement;

// Change de scene quand on appuie sur un bouton (ex : PLAY du blackjack -> scene de la table assise).
// A brancher sur le "When Select" d'un bouton poke -> CasinoSceneSwitch.Load()
public class CasinoSceneSwitch : MonoBehaviour
{
    public string sceneName = "BlackjackTable";

    [ContextMenu("Load")]
    public void Load()
    {
        if (Application.CanStreamedLevelBeLoaded(sceneName)) SceneManager.LoadScene(sceneName);
        else Debug.LogError("[Casino] Scene '" + sceneName + "' absente des Build Settings (File > Build Profiles > Scene List).");
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// The VIP chip (Chip_VIP + its stand VIP_Display) is only in the casino once it has been bought at the ATM.
// When the player comes back from the ATM with it, the stand and the chip appear right next to him.
public class VipChipSpawner : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Apply();
    }

    private static void OnSceneLoaded(Scene s, LoadSceneMode m) => Apply();

#if UNITY_EDITOR
    // editor test (X key in the bar script): buy the chip as if at the ATM and make it appear
    public static void TestGive() { if (CasinoBank.BuyVipChip()) Apply(); }
#endif

    private static void Apply()
    {
        GameObject chip = null, stand = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.parent != null || !t.gameObject.scene.IsValid()) continue;
            if (t.name == "Chip_VIP") chip = t.gameObject;
            else if (t.name == "VIP_Display") stand = t.gameObject;
        }
        bool owned = CasinoBank.HasVipChip;
        if (chip == null)
        {
            // no chip placed in this scene: make one from Resources/Chip_VIP (copied by the menu "Casino/ATM - Add VIP chip key")
            if (!owned || Object.FindAnyObjectByType<BarInteractive>() == null) return;
            var prefab = Resources.Load<GameObject>("Chip_VIP");
            if (prefab == null) { Debug.LogWarning("[Casino] Resources/Chip_VIP prefab missing: run Casino/ATM - Add VIP chip key."); return; }
            chip = Instantiate(prefab);
            chip.name = "Chip_VIP";
            stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stand.name = "VIP_Display";
            Destroy(stand.GetComponent<Collider>());
            stand.AddComponent<BoxCollider>();   // flat top: the chip doesn't roll off
            stand.transform.localScale = new Vector3(0.3f, 0.5f, 0.3f);
            var r = chip.GetComponent<Renderer>();
            if (r != null) stand.GetComponent<Renderer>().sharedMaterial = r.sharedMaterials[r.sharedMaterials.Length - 1];
        }
        chip.SetActive(owned);
        if (stand != null) stand.SetActive(owned);
        if (owned) new GameObject("[VipChipSpawner]").AddComponent<VipChipSpawner>().Place(chip, stand);
    }

    private void Place(GameObject chip, GameObject stand)
    {
        // the model is a real-size chip (~4 cm): bigger, so it is easy to see and to grab
        if (chip.transform.localScale.x < 1.5f) chip.transform.localScale *= 2.5f;
        StartCoroutine(PlaceNextToPlayer(chip, stand));
    }

    // wait for the ATM return to put the player in front of the ATM, then put the stand next to him
    private IEnumerator PlaceNextToPlayer(GameObject chip, GameObject stand)
    {
        for (int i = 0; i < 8; i++) yield return null;
        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (fwd == Vector3.zero) fwd = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 eye = cam.transform.position;
            // the player faces the ATM: try his right, his left, then behind him, and keep the first free spot
            Vector3[] tries = { fwd * 0.7f + right * 0.5f, fwd * 0.7f - right * 0.5f, right * 0.75f, -right * 0.75f, -fwd * 0.8f };
            Vector3 spot = eye + tries[0];
            float floor = eye.y - 1.6f;
            foreach (var off in tries)
            {
                Vector3 p = eye + off;
                float f = LowestHit(p, out bool found);
                if (!found) continue;
                if (Physics.CheckBox(new Vector3(p.x, f + 0.6f, p.z), new Vector3(0.2f, 0.5f, 0.2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                spot = p; floor = f; break;
            }
            Debug.Log("[Casino] VIP chip placed next to the player at " + spot);
            if (stand != null)
            {
                stand.transform.position = new Vector3(spot.x, floor + stand.transform.localScale.y, spot.z);
                chip.transform.position = new Vector3(spot.x, floor + stand.transform.localScale.y * 2f + 0.05f, spot.z);
            }
            else chip.transform.position = new Vector3(spot.x, floor + 1f, spot.z);
            // lying flat, the letters readable from where the player stands
            Vector3 look = new Vector3(spot.x - eye.x, 0f, spot.z - eye.z);
            if (look.sqrMagnitude > 0.0001f) chip.transform.rotation = Quaternion.LookRotation(look);
            // make it easy to spot: a floating label and a small warm light above the stand
            var label = new GameObject("VIP_Label").AddComponent<TMPro.TextMeshPro>();
            label.text = "<b>YOUR VIP CHIP</b>\n<size=60%>Give it to the VIP guard (lounge)\nor order the VIP SPECIAL at the bar</size>";
            label.fontSize = 0.6f;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.color = new Color(1f, 0.82f, 0.3f);
            label.rectTransform.sizeDelta = new Vector2(1.2f, 0.4f);
            label.transform.position = new Vector3(spot.x, floor + 1.45f, spot.z);
            label.transform.rotation = Quaternion.LookRotation(new Vector3(spot.x - eye.x, 0f, spot.z - eye.z));
            label.transform.SetParent(stand != null ? stand.transform : chip.transform, true);
            var lightGo = new GameObject("VIP_Light");
            lightGo.transform.position = new Vector3(spot.x, floor + 1.7f, spot.z);
            lightGo.transform.SetParent(stand != null ? stand.transform : chip.transform, true);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point; l.range = 1.5f; l.intensity = 2.5f; l.color = new Color(1f, 0.8f, 0.4f);
            // an interpolated Rigidbody puts itself back where it was: move the body too
            var rb = chip.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = chip.transform.position;
                rb.rotation = chip.transform.rotation;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }
        Destroy(gameObject);
    }

    // floor under a point: first surface well below the eyes (skips the top of the ATM or a table,
    // and the safety floor far below the casino)
    private static float LowestHit(Vector3 p, out bool found)
    {
        found = false;
        foreach (var h in System.Linq.Enumerable.OrderBy(Physics.RaycastAll(p, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore), h => h.distance))
        {
            if (h.point.y > p.y - 0.9f) continue;
            found = true;
            return h.point.y;
        }
        return p.y - 1.6f;
    }
}

// =====================================================================================
//  BarInteractif.cs  -  Bar interactif pour le casino VR (Unity 6 + Meta XR Interaction SDK)
//
//  INSTALLATION (une seule fois) :
//    1. Mettre ce fichier dans Assets/Scripts/ (PAS dans un dossier Editor).
//    2. Dans Unity : menu  Casino > Bar > Installer le bar interactif
//       -> cree le prefab Assets/Casino/Bar/Bar_Interactif.prefab et le pose sur le comptoir
//          du bar (objet "Comptoir_Dessus"). S'il n'existe pas, un comptoir est cree.
//    3. Ctrl+S, commit du prefab + de la scene.
//
//  EN JEU :
//    - Deux boutons sur le comptoir : BEER et COCKTAIL (au doigt = poke, ou rayon + gachette).
//    - Le barman va au poste, sert (tireuse a biere / shaker + versement), apporte le verre
//      sur le comptoir. Le verre se saisit (grab). Le porter a la bouche le vide (glou-glou).
//    - Les sons sont generes par le script : aucun fichier audio a ajouter.
//
//  TEST SANS CASQUE :
//    - Play, puis regarder l'onglet Scene (on voit tout bouger).
//    - Clavier (cliquer d'abord dans la fenetre Game) : B = biere, C = cocktail.
//    - Ou : clic droit sur le composant BarInteractif dans l'Inspector > "TEST : ..."
// =====================================================================================

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;
#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Surfaces;
#endif

public class BarInteractif : MonoBehaviour
{
    [Header("References (remplies par le menu d'installation)")]
    public Transform barman;
    public GameObject beerTemplate;
    public GameObject cocktailTemplate;
    public Transform beerStation;
    public Transform cocktailStation;
    public Transform deliverySpot;
    public Transform shaker;
    public Transform tapHandle;
    public Renderer beerStream;
    public Renderer cocktailStream;
    public TextMeshPro speech;
    public AudioSource audioSource;

    [Header("Animations du barman (humanoides)")]
    public AnimationClip idleClip;
    public AnimationClip walkClip;

    [Header("Reglages")]
    public float walkSpeed = 1.1f;
    public float beerPourTime = 3f;
    public float shakeTime = 1.6f;
    public float cocktailPourTime = 2f;
    public int maxGlasses = 6;
    public float drinkDistance = 0.22f;   // distance verre <-> tete pour boire

    private static readonly Color[] CocktailColors =
    {
        new Color(0.10f, 0.55f, 1.00f, 0.85f), // blue lagoon
        new Color(1.00f, 0.25f, 0.35f, 0.85f), // cosmopolitan
        new Color(0.45f, 0.95f, 0.30f, 0.85f), // mojito
        new Color(1.00f, 0.60f, 0.10f, 0.85f), // sunrise
    };

    private class Glass
    {
        public GameObject go;
        public Rigidbody rb;
        public Transform pivot;
        public Renderer liquid;
        public Transform foam;
        public float maxHeight;
        public float fill;
        public bool served;
        public float gulpTimer;
    }

    private readonly List<Glass> glasses = new List<Glass>();
    private bool busy;
    private Vector3 barmanHome;
    private Vector3 shakerHome;
    private Quaternion shakerHomeRot;
    private Quaternion tapHandleRot;
    private AudioClip pourClip, shakeClip, dingClip, gulpClip, hiccupClip;

    // ------------------------------------------------------------------ ivresse
    // 1er verre : rien. 2e verre : effet visible. 3e verre et plus : bien bourre (le barman refuse de resservir).
    // L'effet redescend tout seul en ~2 minutes.
    public static int DrinksFinished { get; private set; }
    public static float Drunkness { get; private set; }   // 0 = sobre, 1 = bourre
    [Header("Ivresse")]
    public float soberTimePerDrink = 60f;     // secondes pour faire baisser d'un verre
    private float targetDrunk;
    private Volume drunkVolume;
    private ChromaticAberration drunkCA;
    private LensDistortion drunkLens;
    private Vignette drunkVignette;
    private float hiccupTimer = 5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDrunk() { DrinksFinished = 0; Drunkness = 0f; }
    private Transform head;

    // ------------------------------------------------------------------ animation du barman
    private Animator anim;
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private bool walking;
    private float walkWeight;
    private Transform rUpper, rLower, rHand, lUpper, lLower, lHand;
    private System.Func<Vector3> rightGoal, leftGoal;   // cible des mains (null = bras libres)
    private Vector3 lastRight, lastLeft;
    private float wRight, wLeft;

    // ------------------------------------------------------------------ cycle de vie
    private void Awake()
    {
        if (barman != null) barmanHome = barman.position;
        if (shaker != null) { shakerHome = shaker.position; shakerHomeRot = shaker.rotation; }
        if (tapHandle != null) tapHandleRot = tapHandle.localRotation;
        if (beerStream != null) beerStream.enabled = false;
        if (cocktailStream != null) cocktailStream.enabled = false;
        if (beerTemplate != null) beerTemplate.SetActive(false);
        if (cocktailTemplate != null) cocktailTemplate.SetActive(false);
        BuildSounds();
        BuildDrunkVolume();
        SetupBarmanAnimation();
        Say("What can I get you?");
    }

    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        // Test sans casque : B = biere, C = cocktail (boire : touche E du mode sans casque)
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.bKey.wasPressedThisFrame) OrderBeer();
            if (kb.cKey.wasPressedThisFrame) OrderCocktail();
            if (kb.f2Key.wasPressedThisFrame) OnGlassFinished(); // test : simule un verre bu
        }
#endif
        if (speech != null && barman != null)
            speech.transform.position = barman.position + Vector3.up * 2.15f;

        if (head == null || !head.gameObject.activeInHierarchy)
        {
            if (Camera.main != null) head = Camera.main.transform;
            else { var eye = GameObject.Find("CenterEyeAnchor"); if (eye != null) head = eye.transform; }
        }
        if (head == null) return;

        // boire : verre servi, porte pres de la tete
        foreach (var g in glasses)
        {
            if (g.go == null || !g.served || g.fill <= 0f) continue;
            if (Vector3.Distance(g.go.transform.position, head.position) < drinkDistance)
                DrinkStep(g);
        }
        UpdateDrunk();
    }

    private void DrinkStep(Glass g)
    {
        SetFill(g, g.fill - Time.deltaTime * 0.18f);
        g.gulpTimer -= Time.deltaTime;
        if (g.gulpTimer <= 0f)
        {
            AudioSource.PlayClipAtPoint(gulpClip, g.go.transform.position, 0.7f);
            g.gulpTimer = 0.55f;
        }
        if (g.fill <= 0f) OnGlassFinished();
    }

    private void OnGlassFinished()
    {
        DrinksFinished++;
        targetDrunk = DrinksFinished >= 3 ? 1f : DrinksFinished == 2 ? 0.6f : 0f;
        Drunkness = Mathf.Max(Drunkness, 0.01f);
        if (DrinksFinished == 1) Say("Another one?");
        else if (DrinksFinished == 2) Say("Whoa, take it easy!");
        else Say("I think you've had enough...");
    }

    // ------------------------------------------------------------------ effets d'ivresse
    private void UpdateDrunk()
    {
        // monte doucement vers la cible, puis on dessaoule petit a petit
        if (Drunkness < targetDrunk) Drunkness = Mathf.MoveTowards(Drunkness, targetDrunk, Time.deltaTime * 0.15f);
        else if (targetDrunk > 0f)
        {
            targetDrunk = Mathf.Max(0f, targetDrunk - Time.deltaTime * 0.5f / soberTimePerDrink);
            Drunkness = targetDrunk;
            if (targetDrunk <= 0f) DrinksFinished = 0;
        }
        else Drunkness = Mathf.MoveTowards(Drunkness, 0f, Time.deltaTime * 0.1f);

        if (drunkVolume != null)
        {
            float t = Time.time;
            bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
            drunkVolume.weight = Drunkness;
            drunkCA.intensity.value = 0.7f + 0.3f * Mathf.Sin(t * 1.7f);
            drunkLens.intensity.value = (vr ? 0.12f : 0.35f) * Mathf.Sin(t * 0.8f);
            drunkLens.scale.value = 1f;
            drunkVignette.intensity.value = 0.35f + 0.1f * Mathf.Sin(t * 0.6f);
        }

        // hoquet
        if (Drunkness > 0.5f && head != null)
        {
            hiccupTimer -= Time.deltaTime;
            if (hiccupTimer <= 0f)
            {
                AudioSource.PlayClipAtPoint(hiccupClip, head.position + head.forward * 0.2f, 0.8f);
                hiccupTimer = Random.Range(4f, 9f);
            }
        }
    }

    private void BuildDrunkVolume()
    {
        var go = new GameObject("Effet_Ivresse");
        go.transform.SetParent(transform, false);
        drunkVolume = go.AddComponent<Volume>();
        drunkVolume.isGlobal = true;
        drunkVolume.priority = 100f;
        drunkVolume.weight = 0f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        drunkCA = profile.Add<ChromaticAberration>(true);
        drunkLens = profile.Add<LensDistortion>(true);
        drunkVignette = profile.Add<Vignette>(true);
        drunkVignette.color.Override(new Color(0.15f, 0.02f, 0.05f));
        drunkVolume.sharedProfile = profile;
    }

    // ------------------------------------------------------------------ commandes (boutons)
    [ContextMenu("TEST : commander une biere")]
    public void OrderBeer() { if (TooDrunk()) return; if (!busy) StartCoroutine(Serve(true)); }

    [ContextMenu("TEST : commander un cocktail")]
    public void OrderCocktail() { if (TooDrunk()) return; if (!busy) StartCoroutine(Serve(false)); }

    private bool TooDrunk()
    {
        if (Drunkness < 0.9f) return false;
        Say("No more for you, friend. Have some water!");
        PlayOneShot(hiccupClip, 0.8f);
        if (!busy) StartCoroutine(Wave(1.2f));
        return true;
    }

    [ContextMenu("TEST : boire le dernier verre")]
    public void DrinkLastGlass()
    {
        for (int i = glasses.Count - 1; i >= 0; i--)
            if (glasses[i].go != null && glasses[i].served && glasses[i].fill > 0f) { StartCoroutine(DrinkTest(glasses[i])); return; }
    }

    private IEnumerator DrinkTest(Glass g)
    {
        while (g.go != null && g.fill > 0f)
        {
            DrinkStep(g);
            yield return null;
        }
    }

    private IEnumerator Serve(bool beer)
    {
        busy = true;
        Say(beer ? "One beer, coming right up!" : "One cocktail, coming right up!");
        PlayOneShot(dingClip, 0.6f);

        Transform station = beer ? beerStation : cocktailStation;
        yield return Walk(AlongBar(station.position), null);
        FaceCustomers();

        Glass g = Spawn(beer ? beerTemplate : cocktailTemplate, station.position);
        if (!beer && g.liquid != null)
        {
            Color c = CocktailColors[Random.Range(0, CocktailColors.Length)];
            g.liquid.material.SetColor("_BaseColor", c);
            if (cocktailStream != null) cocktailStream.material.SetColor("_BaseColor", c);
        }

        if (beer)
        {
            // main gauche tient le verre, main droite tire la poignee
            leftGoal = () => g.go.transform.position + Vector3.up * 0.07f;
            if (tapHandle != null) rightGoal = () => tapHandle.position + tapHandle.up * 0.12f;
            yield return new WaitForSeconds(0.45f);
            if (tapHandle != null) tapHandle.localRotation = tapHandleRot * Quaternion.Euler(-35f, 0f, 0f);
            yield return Pour(g, beerStream, beerPourTime);
            if (tapHandle != null) tapHandle.localRotation = tapHandleRot;
            yield return new WaitForSeconds(0.2f);
        }
        else if (shaker != null)
        {
            // le barman prend le shaker a deux mains et secoue
            rightGoal = () => shaker.position + Vector3.up * 0.1f + barman.right * 0.045f;
            leftGoal = () => shaker.position + Vector3.up * 0.1f - barman.right * 0.045f;
            yield return new WaitForSeconds(0.45f);
            yield return MoveTo(shaker, Hand() + Vector3.up * 0.15f, 0.4f);
            PlayOneShot(shakeClip, 0.8f);
            Vector3 hand = Hand() + Vector3.up * 0.15f;
            for (float t = 0f; t < shakeTime; t += Time.deltaTime)
            {
                shaker.position = hand + Vector3.up * (Mathf.Sin(t * 32f) * 0.07f);
                shaker.rotation = shakerHomeRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 32f) * 15f);
                yield return null;
            }
            // il verse dans le verre : main droite sur le shaker, main gauche tient le verre
            leftGoal = () => g.go.transform.position + Vector3.up * 0.05f;
            yield return MoveTo(shaker, station.position + Vector3.up * 0.3f + barman.right * 0.05f, 0.4f);
            shaker.rotation = shakerHomeRot * Quaternion.Euler(0f, 0f, 115f);
            yield return Pour(g, cocktailStream, cocktailPourTime);
            shaker.rotation = shakerHomeRot;
            leftGoal = null;
            yield return MoveTo(shaker, shakerHome, 0.4f);
        }
        else
        {
            yield return Pour(g, cocktailStream, cocktailPourTime);
        }

        // il apporte le verre dans la main droite
        leftGoal = null;
        rightGoal = () => g.go.transform.position + Vector3.up * 0.06f;
        yield return MoveTo(g.go.transform, Hand(), 0.35f);
        yield return Walk(AlongBar(deliverySpot.position), g.go.transform);
        FaceCustomers();
        yield return MoveTo(g.go.transform, deliverySpot.position, 0.5f);
        g.rb.isKinematic = false;
        g.served = true;
        Say(beer ? "Here's your beer. Cheers!" : "Here's your cocktail. Enjoy!");
        PlayOneShot(dingClip, 0.6f);
        yield return Wave(1.4f);

        yield return Walk(barmanHome, null);
        FaceCustomers();
        busy = false;
        yield return new WaitForSeconds(4f);
        if (!busy) Say("What can I get you?");
    }

    private IEnumerator Pour(Glass g, Renderer stream, float duration)
    {
        if (stream != null) stream.enabled = true;
        if (audioSource != null) { audioSource.clip = pourClip; audioSource.loop = true; audioSource.Play(); }
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            SetFill(g, t / duration);
            yield return null;
        }
        SetFill(g, 1f);
        if (audioSource != null) { audioSource.Stop(); audioSource.loop = false; }
        if (stream != null) stream.enabled = false;
    }

    // ------------------------------------------------------------------ deplacements
    private IEnumerator Walk(Vector3 target, Transform carried)
    {
        if (barman == null) yield break;
        float bob = 0f;
        walking = true;
        Vector3 flatTarget = new Vector3(target.x, barmanHome.y, target.z);
        while (true)
        {
            Vector3 pos = new Vector3(barman.position.x, barmanHome.y, barman.position.z);
            Vector3 delta = flatTarget - pos;
            if (delta.magnitude < 0.02f) break;
            Vector3 dir = delta.normalized;
            barman.rotation = Quaternion.Slerp(barman.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);
            pos += dir * Mathf.Min(walkSpeed * Time.deltaTime, delta.magnitude);
            bob += Time.deltaTime * 11f;
            float bobY = walkClip != null && anim != null ? 0f : Mathf.Abs(Mathf.Sin(bob)) * 0.03f;
            barman.position = pos + Vector3.up * bobY;
            if (carried != null) carried.position = Hand();
            yield return null;
        }
        barman.position = flatTarget;
        walking = false;
    }

    private IEnumerator MoveTo(Transform t, Vector3 target, float duration)
    {
        Vector3 start = t.position;
        for (float u = 0f; u < 1f; u += Time.deltaTime / duration)
        {
            t.position = Vector3.Lerp(start, target, Mathf.SmoothStep(0f, 1f, u));
            yield return null;
        }
        t.position = target;
    }

    private Vector3 AlongBar(Vector3 point)
    {
        float offset = Vector3.Dot(point - barmanHome, transform.right);
        return barmanHome + transform.right * offset;
    }

    private Vector3 Hand()
    {
        return barman.position + barman.forward * 0.35f + Vector3.up * 1.05f;
    }

    private void FaceCustomers()
    {
        if (barman != null) barman.rotation = Quaternion.LookRotation(transform.forward);
    }

    // ------------------------------------------------------------------ animation : bras et marche
    private IEnumerator Wave(float duration)
    {
        if (barman == null) yield break;
        leftGoal = null;
        float start = Time.time;
        rightGoal = () => barman.position + Vector3.up * 1.75f + barman.forward * 0.2f
                          + barman.right * (0.3f + Mathf.Sin((Time.time - start) * 9f) * 0.12f);
        yield return new WaitForSeconds(duration);
        rightGoal = null;
    }

    private void SetupBarmanAnimation()
    {
        if (barman == null) return;
        anim = barman.GetComponentInChildren<Animator>();
        if (anim == null || !anim.isHuman) { anim = null; return; }
        anim.applyRootMotion = false;
        rUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rLower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        lUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        lLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);

        if (idleClip == null) return;
        graph = PlayableGraph.Create("Barman");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Barman", anim);
        mixer = AnimationMixerPlayable.Create(graph, 2);
        graph.Connect(AnimationClipPlayable.Create(graph, idleClip), 0, mixer, 0);
        if (walkClip != null) graph.Connect(AnimationClipPlayable.Create(graph, walkClip), 0, mixer, 1);
        mixer.SetInputWeight(0, 1f);
        mixer.SetInputWeight(1, 0f);
        output.SetSourcePlayable(mixer);
        graph.Play();
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    private void LateUpdate()
    {
        if (anim == null) return;
        // melange repos / marche
        if (mixer.IsValid())
        {
            walkWeight = Mathf.MoveTowards(walkWeight, walking && walkClip != null ? 1f : 0f, Time.deltaTime * 5f);
            mixer.SetInputWeight(0, 1f - walkWeight);
            mixer.SetInputWeight(1, walkWeight);
        }
        // bras : on part de la pose animee et on amene les mains vers leur cible
        wRight = Mathf.MoveTowards(wRight, rightGoal != null ? 1f : 0f, Time.deltaTime * 4f);
        wLeft = Mathf.MoveTowards(wLeft, leftGoal != null ? 1f : 0f, Time.deltaTime * 4f);
        if (rightGoal != null) lastRight = rightGoal();
        if (leftGoal != null) lastLeft = leftGoal();
        if (wRight > 0f) SolveArm(rUpper, rLower, rHand, lastRight, Mathf.SmoothStep(0f, 1f, wRight));
        if (wLeft > 0f) SolveArm(lUpper, lLower, lHand, lastLeft, Mathf.SmoothStep(0f, 1f, wLeft));
    }

    // IK analytique a deux os (epaule -> coude -> main)
    private void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, float weight)
    {
        if (upper == null || lower == null || hand == null) return;
        Quaternion upper0 = upper.rotation, lower0 = lower.rotation;
        Vector3 a = upper.position, b = lower.position, c = hand.position;
        float lab = (b - a).magnitude, lcb = (c - b).magnitude;
        float lat = Mathf.Clamp((target - a).magnitude, 0.01f, lab + lcb - 0.01f);

        float acAb0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((c - a).normalized, (b - a).normalized), -1f, 1f));
        float baBc0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((a - b).normalized, (c - b).normalized), -1f, 1f));
        float acAt0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((c - a).normalized, (target - a).normalized), -1f, 1f));
        float acAb1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
        float baBc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f));

        // plan du coude : coude vers le bas et l'arriere
        Vector3 pole = a - barman.up * 0.6f - barman.forward * 0.3f;
        Vector3 axis0 = Vector3.Cross(c - a, b - a);
        if (axis0.sqrMagnitude < 1e-6f) axis0 = Vector3.Cross(c - a, pole - a);
        axis0.Normalize();
        Vector3 axis1 = Vector3.Cross(c - a, target - a);
        if (axis1.sqrMagnitude < 1e-8f) axis1 = axis0; else axis1.Normalize();

        Quaternion upperLocal0 = upper.localRotation, lowerLocal0 = lower.localRotation;
        Quaternion invU = Quaternion.Inverse(upper0), invL = Quaternion.Inverse(lower0);
        Quaternion upperLocal = upperLocal0
            * Quaternion.AngleAxis((acAb1 - acAb0) * Mathf.Rad2Deg, invU * axis0)
            * Quaternion.AngleAxis(acAt0 * Mathf.Rad2Deg, invU * axis1);
        Quaternion lowerLocal = lowerLocal0 * Quaternion.AngleAxis((baBc1 - baBc0) * Mathf.Rad2Deg, invL * axis0);
        upper.localRotation = Quaternion.Slerp(upperLocal0, upperLocal, weight);
        lower.localRotation = Quaternion.Slerp(lowerLocal0, lowerLocal, weight);
    }

    // ------------------------------------------------------------------ verres
    private Glass Spawn(GameObject template, Vector3 position)
    {
        var go = Instantiate(template, position, transform.rotation);
        go.name = template.name.Replace("Modele_", "") + "_Servi";
        go.SetActive(true);
        var g = new Glass
        {
            go = go,
            rb = go.GetComponent<Rigidbody>(),
            pivot = go.transform.Find("LiquidPivot"),
            foam = go.transform.Find("Foam"),
        };
        if (g.pivot != null)
        {
            g.maxHeight = g.pivot.localScale.y;
            g.liquid = g.pivot.GetComponentInChildren<Renderer>();
        }
        if (g.rb != null) g.rb.isKinematic = true;
        SetFill(g, 0f);
        glasses.Add(g);

        glasses.RemoveAll(x => x.go == null);
        while (glasses.Count > maxGlasses)
        {
            Destroy(glasses[0].go);
            glasses.RemoveAt(0);
        }
        return g;
    }

    private void SetFill(Glass g, float fill)
    {
        g.fill = Mathf.Clamp01(fill);
        if (g.pivot != null)
        {
            Vector3 s = g.pivot.localScale;
            g.pivot.localScale = new Vector3(s.x, Mathf.Max(0.0001f, g.maxHeight * g.fill), s.z);
        }
        if (g.liquid != null) g.liquid.enabled = g.fill > 0.01f;
        if (g.foam != null)
        {
            g.foam.gameObject.SetActive(g.fill > 0.6f);
            if (g.pivot != null)
                g.foam.localPosition = new Vector3(0f, g.pivot.localPosition.y + g.maxHeight * g.fill + 0.006f, 0f);
        }
    }

    // ------------------------------------------------------------------ texte et sons
    private void Say(string text)
    {
        if (speech != null) speech.text = text;
    }

    private void PlayOneShot(AudioClip clip, float volume)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume);
    }

    private void BuildSounds()
    {
        var rng = new System.Random(7);
        float lp = 0f;
        pourClip = MakeClip("Pour", 2f, t =>
        {
            lp += 0.12f * ((float)rng.NextDouble() * 2f - 1f - lp);
            return lp * 1.6f * (0.8f + 0.2f * Mathf.Sin(t * 40f));
        });
        shakeClip = MakeClip("Shake", 1.6f, t =>
        {
            float gate = Mathf.Sin(t * 2f * Mathf.PI * 5f) > 0.2f ? 1f : 0.15f;
            return ((float)rng.NextDouble() * 2f - 1f) * 0.35f * gate;
        });
        dingClip = MakeClip("Ding", 0.8f, t =>
            Mathf.Sin(2f * Mathf.PI * 1318f * t) * Mathf.Exp(-4f * t) * 0.35f +
            Mathf.Sin(2f * Mathf.PI * 1760f * t) * Mathf.Exp(-5f * t) * 0.2f);
        hiccupClip = MakeClip("Hiccup", 0.3f, t =>
            Mathf.Sin(2f * Mathf.PI * (520f - 900f * t) * t) * Mathf.Exp(-16f * t) * 0.8f +
            ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-40f * t) * 0.4f);
        gulpClip = MakeClip("Gulp", 0.25f, t =>
            Mathf.Sin(2f * Mathf.PI * (140f - 220f * t) * t) * Mathf.Exp(-14f * t) * 0.8f);
    }

    private static AudioClip MakeClip(string name, float duration, System.Func<float, float> f)
    {
        const int rate = 22050;
        int n = Mathf.CeilToInt(rate * duration);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float fade = Mathf.Min(1f, t * 40f) * Mathf.Min(1f, (duration - t) * 20f);
            data[i] = Mathf.Clamp(f(t) * fade, -1f, 1f);
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

#if UNITY_EDITOR
// =====================================================================================
//  Menu d'installation : construit le bar complet et l'enregistre en prefab.
// =====================================================================================
public static class BarInteractifSetup
{
    private const string Folder = "Assets/Casino/Bar";
    private const string PrefabPath = Folder + "/Bar_Interactif.prefab";
    private const string BarmanPath = "Assets/ithappy/Casino_Free/Prefabs/Ready_Characters/200.prefab";
    private const string HandGrabTemplateGuid = "6ee61821e0d5b094a8d732834b365b21"; // template ISDK "Add Grab Interaction"

    [MenuItem("Casino/Bar/Installer le bar interactif", false, 100)]
    public static void Install()
    {
        if (Object.FindFirstObjectByType<BarInteractif>() != null)
        {
            EditorUtility.DisplayDialog("Bar", "Un bar interactif est deja dans la scene.", "OK");
            return;
        }
        EnsureFolder();

        // Si le prefab existe deja (ex. cree par un autre membre du groupe), on l'utilise.
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existing != null)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(existing);
            Undo.RegisterCreatedObjectUndo(inst, "Bar");
            float h;
            PlaceOnCounter(inst.transform, out h);
            Finish(inst);
            return;
        }

        var root = new GameObject("Bar_Interactif");
        Undo.RegisterCreatedObjectUndo(root, "Bar");
        float counterHeight;
        float counterDepth = PlaceOnCounter(root.transform, out counterHeight);
        if (counterDepth <= 0f)
        {
            counterHeight = 1.1f;
            counterDepth = 0.7f;
            var counter = GameObject.CreatePrimitive(PrimitiveType.Cube);
            counter.name = "Comptoir_Bar";
            counter.transform.SetParent(root.transform, false);
            counter.transform.localPosition = new Vector3(0f, counterHeight / 2f, -counterDepth / 2f);
            counter.transform.localScale = new Vector3(3.6f, counterHeight, counterDepth);
            counter.GetComponent<MeshRenderer>().sharedMaterial = Mat("Bar_Bois", new Color(0.22f, 0.11f, 0.05f));
        }
        Build(root, counterHeight, counterDepth);
        PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.UserAction);
        Finish(root);
    }

    private static void Finish(GameObject root)
    {
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = root;
        Debug.Log("[Bar] Bar interactif installe (" + PrefabPath + "). Fais Ctrl+S puis commit le prefab et la scene.");
    }

    private const string IdleClipPath = "Assets/ithappy/Casino_Free/Animations/Animation_Controllers/Idle.anim";
    private const string WalkClipPath = "Assets/ithappy/Casino_Free/Animations/Adult/Adult_Walk.anim";

    private static void AssignClips(BarInteractif bar)
    {
        bar.idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClipPath);
        bar.walkClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(WalkClipPath);
        if (bar.idleClip == null) Debug.LogWarning("[Bar] Animation Idle introuvable : " + IdleClipPath);
        if (bar.walkClip == null) Debug.LogWarning("[Bar] Animation de marche introuvable : " + WalkClipPath);
    }

    // Met a jour un bar deja installe (prefab) avec les animations du barman.
    [MenuItem("Casino/Bar/Animer le barman (mise a jour du bar existant)", false, 101)]
    public static void UpdateBarmanAnimations()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
        {
            EditorUtility.DisplayDialog("Bar", "Prefab " + PrefabPath + " introuvable : installe d'abord le bar.", "OK");
            return;
        }
        var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        var bar = contents.GetComponent<BarInteractif>();
        if (bar != null) AssignClips(bar);
        PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
        PrefabUtility.UnloadPrefabContents(contents);
        Debug.Log("[Bar] Animations du barman ajoutees au prefab. Fais Ctrl+S.");
    }

    // Pose la racine sur le bord avant du comptoir existant. Renvoie la profondeur du comptoir (0 si absent).
    private static float PlaceOnCounter(Transform root, out float height)
    {
        height = 1.1f;
        var top = GameObject.Find("Comptoir_Dessus");
        if (top == null)
        {
            var sv = SceneView.lastActiveSceneView;
            Vector3 p = sv != null ? sv.pivot : Vector3.zero;
            root.position = new Vector3(p.x, 0f, p.z);
            Debug.LogWarning("[Bar] 'Comptoir_Dessus' introuvable : bar pose au centre de la vue Scene. Deplace-le (fleche bleue = cote clients).");
            return 0f;
        }
        Bounds b = top.GetComponent<Renderer>().bounds;
        height = b.max.y;
        // le comptoir du casino longe le mur ouest : les clients sont du cote +X
        root.position = new Vector3(b.max.x, 0f, b.center.z);
        root.rotation = Quaternion.Euler(0f, 90f, 0f);
        return b.size.x;
    }

    private static void Build(GameObject rootGo, float h, float depth)
    {
        Transform root = rootGo.transform;
        var bar = rootGo.AddComponent<BarInteractif>();

        var gold = Mat("Bar_Or", new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        var steel = Mat("Bar_Inox", new Color(0.75f, 0.77f, 0.8f), 1f, 0.9f);
        var black = Mat("Bar_Noir", new Color(0.04f, 0.04f, 0.04f), 0.2f, 0.8f);
        var beerMat = Mat("Bar_Biere", new Color(0.95f, 0.62f, 0.12f, 0.9f), 0f, 0.9f, true);

        // --- stations sur le comptoir (axe local X = le long du bar, Z+ = cote clients)
        bar.beerStation = Point(root, "Poste_Biere", new Vector3(-0.7f, h, -0.38f));
        bar.cocktailStation = Point(root, "Poste_Cocktail", new Vector3(0.7f, h, -0.38f));
        bar.deliverySpot = Point(root, "Point_Service", new Vector3(0f, h, -0.2f));

        // --- tireuse a biere
        var tap = new GameObject("Tireuse").transform;
        tap.SetParent(root, false);
        Prim(tap, PrimitiveType.Cylinder, "Colonne", new Vector3(-0.7f, h + 0.2f, -0.56f), new Vector3(0.05f, 0.2f, 0.05f), gold);
        Prim(tap, PrimitiveType.Cube, "Bec", new Vector3(-0.7f, h + 0.37f, -0.47f), new Vector3(0.035f, 0.035f, 0.2f), gold);
        var handlePivot = new GameObject("Poignee_Pivot").transform;
        handlePivot.SetParent(tap, false);
        handlePivot.localPosition = new Vector3(-0.7f, h + 0.4f, -0.56f);
        Prim(handlePivot, PrimitiveType.Cylinder, "Poignee", handlePivot.position + Vector3.up * 0.07f, new Vector3(0.025f, 0.07f, 0.025f), black, true);
        bar.tapHandle = handlePivot;
        bar.beerStream = Prim(tap, PrimitiveType.Cylinder, "Jet_Biere", root.TransformPoint(new Vector3(-0.7f, h + 0.26f, -0.38f)), new Vector3(0.012f, 0.1f, 0.012f), beerMat).GetComponent<Renderer>();

        // --- shaker et jet du cocktail
        var shakerGo = new GameObject("Shaker").transform;
        shakerGo.SetParent(root, false);
        shakerGo.localPosition = new Vector3(1.0f, h, -0.5f);
        Prim(shakerGo, PrimitiveType.Cylinder, "Corps", shakerGo.position + Vector3.up * 0.09f, new Vector3(0.075f, 0.09f, 0.075f), steel, true);
        Prim(shakerGo, PrimitiveType.Sphere, "Bouchon", shakerGo.position + Vector3.up * 0.19f, new Vector3(0.07f, 0.04f, 0.07f), steel, true);
        bar.shaker = shakerGo;
        var cocktailStreamMat = Mat("Bar_Jet_Cocktail", new Color(0.1f, 0.55f, 1f, 0.85f), 0f, 0.9f, true);
        bar.cocktailStream = Prim(root, PrimitiveType.Cylinder, "Jet_Cocktail", root.TransformPoint(new Vector3(0.7f, h + 0.22f, -0.38f)), new Vector3(0.01f, 0.08f, 0.01f), cocktailStreamMat).GetComponent<Renderer>();

        // --- modeles de verres (inactifs, copies a chaque commande)
        bar.beerTemplate = BuildBeer(root, new Vector3(-1.4f, h, -0.45f), beerMat);
        bar.cocktailTemplate = BuildCocktail(root, new Vector3(1.4f, h, -0.45f));

        // --- barman derriere le comptoir
        var barmanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarmanPath);
        GameObject barman;
        if (barmanPrefab != null)
        {
            barman = (GameObject)PrefabUtility.InstantiatePrefab(barmanPrefab, root);
            barman.name = "Barman";
        }
        else
        {
            barman = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            barman.name = "Barman";
            barman.transform.SetParent(root, false);
            barman.transform.localScale = new Vector3(0.5f, 0.85f, 0.4f);
        }
        barman.transform.localPosition = new Vector3(0f, 0f, -(depth + 0.2f));
        barman.transform.localRotation = Quaternion.identity;
        if (barmanPrefab == null) barman.transform.localPosition += Vector3.up * 0.85f;
        bar.barman = barman.transform;
        AssignClips(bar);

        // --- bulle de dialogue
        var speech = new GameObject("Bulle_Barman");
        speech.transform.SetParent(root, false);
        speech.transform.localPosition = new Vector3(0f, 2.15f, -(depth + 0.2f));
        speech.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        var tmp = speech.AddComponent<TextMeshPro>();
        tmp.text = "What can I get you?";
        tmp.fontSize = 1.2f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.85f, 0.4f);
        tmp.rectTransform.sizeDelta = new Vector2(2f, 0.4f);
        bar.speech = tmp;

        // --- son (spatial)
        var audio = rootGo.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.spatialize = true;
        audio.minDistance = 1f;
        audio.maxDistance = 10f;
        bar.audioSource = audio;

        // --- boutons de commande
        Quaternion faceCustomers = root.rotation * Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(45f, 0f, 0f);
        Button(root, "Bouton_Beer", root.TransformPoint(new Vector3(-0.45f, h + 0.05f, -0.07f)), faceCustomers, "BEER", bar.OrderBeer);
        Button(root, "Bouton_Cocktail", root.TransformPoint(new Vector3(0.45f, h + 0.05f, -0.07f)), faceCustomers, "COCKTAIL", bar.OrderCocktail);
    }

    // ------------------------------------------------------------------ verres
    private static GameObject BuildBeer(Transform parent, Vector3 localPos, Material beerMat)
    {
        var glass = GlassMat();
        var root = new GameObject("Modele_Biere");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.075f, 0f);
        col.size = new Vector3(0.085f, 0.15f, 0.085f);
        Prim(root.transform, PrimitiveType.Cylinder, "Verre", root.transform.TransformPoint(new Vector3(0f, 0.075f, 0f)), new Vector3(0.08f, 0.075f, 0.08f), glass, true);
        Prim(root.transform, PrimitiveType.Cylinder, "Fond", root.transform.TransformPoint(new Vector3(0f, 0.004f, 0f)), new Vector3(0.08f, 0.004f, 0.08f), glass, true);
        var pivot = new GameObject("LiquidPivot").transform;
        pivot.SetParent(root.transform, false);
        pivot.localPosition = new Vector3(0f, 0.008f, 0f);
        pivot.localScale = new Vector3(1f, 0.13f, 1f);
        var liq = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        liq.name = "Liquide";
        Object.DestroyImmediate(liq.GetComponent<Collider>());
        liq.transform.SetParent(pivot, false);
        liq.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        liq.transform.localScale = new Vector3(0.072f, 0.5f, 0.072f);
        liq.GetComponent<MeshRenderer>().sharedMaterial = beerMat;
        var foam = Prim(root.transform, PrimitiveType.Cylinder, "Foam", root.transform.TransformPoint(new Vector3(0f, 0.145f, 0f)), new Vector3(0.075f, 0.009f, 0.075f), Mat("Bar_Mousse", new Color(1f, 0.97f, 0.9f)), true);
        foam.transform.SetParent(root.transform, true);
        FinishGlass(root, 0.4f);
        return root;
    }

    private static GameObject BuildCocktail(Transform parent, Vector3 localPos)
    {
        var glass = GlassMat();
        var root = new GameObject("Modele_Cocktail");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.08f, 0f);
        col.size = new Vector3(0.11f, 0.16f, 0.11f);
        Transform t = root.transform;
        Prim(t, PrimitiveType.Cylinder, "Pied", t.TransformPoint(new Vector3(0f, 0.004f, 0f)), new Vector3(0.07f, 0.004f, 0.07f), glass, true);
        Prim(t, PrimitiveType.Cylinder, "Tige", t.TransformPoint(new Vector3(0f, 0.045f, 0f)), new Vector3(0.012f, 0.04f, 0.012f), glass, true);
        Prim(t, PrimitiveType.Cylinder, "Coupe", t.TransformPoint(new Vector3(0f, 0.12f, 0f)), new Vector3(0.11f, 0.035f, 0.11f), glass, true);
        var pivot = new GameObject("LiquidPivot").transform;
        pivot.SetParent(t, false);
        pivot.localPosition = new Vector3(0f, 0.088f, 0f);
        pivot.localScale = new Vector3(1f, 0.055f, 1f);
        var liq = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        liq.name = "Liquide";
        Object.DestroyImmediate(liq.GetComponent<Collider>());
        liq.transform.SetParent(pivot, false);
        liq.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        liq.transform.localScale = new Vector3(0.1f, 0.5f, 0.1f);
        liq.GetComponent<MeshRenderer>().sharedMaterial = Mat("Bar_Cocktail", new Color(0.1f, 0.55f, 1f, 0.85f), 0f, 0.9f, true);
        var lemon = Prim(t, PrimitiveType.Cylinder, "Citron", t.TransformPoint(new Vector3(0.055f, 0.155f, 0f)), new Vector3(0.045f, 0.003f, 0.045f), Mat("Bar_Citron", new Color(1f, 0.9f, 0.2f)), true);
        lemon.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        var straw = Prim(t, PrimitiveType.Cylinder, "Paille", t.TransformPoint(new Vector3(-0.02f, 0.17f, 0.01f)), new Vector3(0.007f, 0.07f, 0.007f), Mat("Bar_Paille", new Color(0.9f, 0.1f, 0.15f)), true);
        straw.transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
        Prim(t, PrimitiveType.Sphere, "Cerise", t.TransformPoint(new Vector3(0.015f, 0.15f, 0.025f)), Vector3.one * 0.02f, Mat("Bar_Cerise", new Color(0.7f, 0.02f, 0.08f)), true);
        FinishGlass(root, 0.3f);
        return root;
    }

    private static void FinishGlass(GameObject root, float mass)
    {
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        MakeGrabbable(root, rb);
        root.SetActive(false);
    }

    // Equivalent du Quick Action "Add Grab Interaction" (Interaction SDK)
    private static void MakeGrabbable(GameObject target, Rigidbody rb)
    {
        var grabbable = target.AddComponent<Grabbable>();
        grabbable.InjectOptionalTargetTransform(target.transform);
        grabbable.InjectOptionalRigidbody(rb);
        var template = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(HandGrabTemplateGuid));
        if (template == null)
        {
            Debug.LogWarning("[Bar] Template de grab introuvable : fais clic droit > Interaction SDK > Add Grab Interaction sur " + target.name);
            return;
        }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(template, target.transform);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        var hgi = inst.GetComponent<HandGrabInteractable>();
        if (hgi != null) { hgi.InjectRigidbody(rb); hgi.InjectOptionalPointableElement(grabbable); }
        var gi = inst.GetComponent<GrabInteractable>();
        if (gi != null) { gi.InjectRigidbody(rb); gi.InjectOptionalPointableElement(grabbable); }
    }

    // ------------------------------------------------------------------ boutons (poke + rayon)
    private static void Button(Transform parent, string name, Vector3 pos, Quaternion rot, string label, UnityAction action)
    {
        string path = AssetDatabase.FindAssets("OculusInteractionSamplePokeButton t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => p.EndsWith("/OculusInteractionSamplePokeButton.prefab"));
        var prefab = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (prefab == null) { Debug.LogError("[Bar] Prefab de bouton poke introuvable (Meta Interaction SDK)."); return; }

        var btn = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        btn.name = name;
        btn.transform.SetPositionAndRotation(pos, rot);
        foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true)) t.text = label;

        // le bouton d'exemple Meta est enorme : on le ramene a ~18 cm
        var panel = btn.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
        var rends = panel != null ? new Renderer[] { panel } : btn.GetComponentsInChildren<Renderer>(true);
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            float width = Mathf.Max(b.size.x, b.size.z);
            if (width > 0.001f) btn.transform.localScale *= 0.18f / width;
        }

        var poke = btn.GetComponentInChildren<PokeInteractable>(true);
        if (poke != null)
        {
            var wrapper = Undo.AddComponent<InteractableUnityEventWrapper>(btn);
            wrapper.InjectAllInteractableUnityEventWrapper(poke);
            UnityEventTools.AddPersistentListener(wrapper.WhenSelect, action);
        }

        // rayon : viser + gachette
        var all = btn.GetComponentsInChildren<Renderer>(true);
        if (all.Length == 0) return;
        Bounds bb = all[0].bounds;
        foreach (var r in all) bb.Encapsulate(r.bounds);
        var rayGo = new GameObject("Rayon");
        rayGo.transform.SetParent(btn.transform, true);
        rayGo.transform.position = bb.center;
        rayGo.transform.rotation = Quaternion.identity;
        var box = rayGo.AddComponent<BoxCollider>();
        box.isTrigger = true;
        Vector3 s = rayGo.transform.lossyScale;
        box.size = new Vector3(bb.size.x / s.x, Mathf.Max(bb.size.y, 0.03f) / s.y, bb.size.z / s.z);
        var surf = rayGo.AddComponent<ColliderSurface>();
        surf.InjectAllColliderSurface(box);
        var ray = rayGo.AddComponent<RayInteractable>();
        ray.InjectAllRayInteractable(surf);
        var rw = Undo.AddComponent<InteractableUnityEventWrapper>(rayGo);
        rw.InjectAllInteractableUnityEventWrapper(ray);
        UnityEventTools.AddPersistentListener(rw.WhenSelect, action);
    }

    // ------------------------------------------------------------------ utilitaires
    private static Transform Point(Transform parent, string name, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    private static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 worldPos, Vector3 localScale, Material m, bool noCollider = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (noCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Casino")) AssetDatabase.CreateFolder("Assets", "Casino");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Casino", "Bar");
    }

    private static Material GlassMat()
    {
        return Mat("Bar_Verre", new Color(0.85f, 0.95f, 1f, 0.22f), 0f, 0.95f, true);
    }

    private static Material Mat(string name, Color c, float metal = 0f, float smooth = 0.5f, bool transparent = false)
    {
        EnsureFolder();
        string path = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
#endif

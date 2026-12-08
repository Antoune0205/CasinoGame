// =====================================================================================
//  NpcAnimator.cs  -  Anime un personnage du pack (humanoide) sans Animator Controller.
//  - idleClips : animations de repos, il en change de temps en temps (fondu).
//  - waypoints (optionnel, 2 points ou plus) : il marche de point en point avec walkClip
//    et fait une pause entre chaque.
//  Rempli automatiquement par le menu Casino > 10.
// =====================================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public class NpcAnimator : MonoBehaviour
{
    public AnimationClip[] idleClips;
    public AnimationClip walkClip;
    public Vector3[] waypoints;
    public float walkSpeed = 0.9f;
    public Vector2 pauseRange = new Vector2(3f, 7f);
    public Vector2 idleSwitchRange = new Vector2(4f, 9f);
    public float idleSpeed = 1f;

    [Header("Variete")]
    public bool randomizeSkin = true;   // couleurs de vetements / cheveux / peau differentes
    public int skinSeed;                // meme graine = meme tenue a chaque lancement
    public bool lookAtPlayer = true;    // tourne la tete vers le joueur quand il passe a cote

    private Animator anim;
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private float[] weights;
    private int current;
    private int walkIndex = -1;
    private Transform headBone, player;
    private float lookWeight;
    private float turnTimer;
    private Quaternion baseRotation;
    private bool skinApplied;

    private static readonly Color[] Hair =
    {
        new Color(0.12f, 0.08f, 0.06f), new Color(0.35f, 0.2f, 0.1f), new Color(0.85f, 0.7f, 0.4f),
        new Color(0.6f, 0.6f, 0.6f), new Color(0.55f, 0.2f, 0.08f), new Color(0.05f, 0.05f, 0.05f)
    };
    private static readonly Color[] Skin =
    {
        Color.white, new Color(1f, 0.92f, 0.85f), new Color(0.8f, 0.65f, 0.55f), new Color(0.6f, 0.45f, 0.38f)
    };

    private void OnEnable()
    {
        anim = GetComponentInChildren<Animator>();
        if (randomizeSkin && !skinApplied) ApplySkin();
        if (anim != null && anim.isHuman) headBone = anim.GetBoneTransform(HumanBodyBones.Head);
        baseRotation = transform.rotation;
        int idleCount = idleClips != null ? idleClips.Length : 0;
        if (anim == null || (idleCount == 0 && walkClip == null)) return;   // anime par un autre systeme (ex. joueur assis a une machine)
        anim.applyRootMotion = false;

        graph = PlayableGraph.Create(name);
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        int n = idleCount + (walkClip != null ? 1 : 0);
        mixer = AnimationMixerPlayable.Create(graph, n);
        for (int i = 0; i < idleCount; i++)
        {
            var p = AnimationClipPlayable.Create(graph, idleClips[i]);
            p.SetTime(Random.Range(0f, idleClips[i].length));   // tout le monde ne bouge pas en meme temps
            p.SetSpeed(idleSpeed * Random.Range(0.9f, 1.1f));
            graph.Connect(p, 0, mixer, i);
        }
        if (walkClip != null)
        {
            walkIndex = n - 1;
            graph.Connect(AnimationClipPlayable.Create(graph, walkClip), 0, mixer, walkIndex);
        }
        weights = new float[n];
        current = idleCount > 0 ? Random.Range(0, idleCount) : walkIndex;
        weights[current] = 1f;
        for (int i = 0; i < n; i++) mixer.SetInputWeight(i, weights[i]);
        AnimationPlayableOutput.Create(graph, name, anim).SetSourcePlayable(mixer);
        graph.Play();

        if (waypoints != null && waypoints.Length >= 2 && walkClip != null) StartCoroutine(Wander());
        else if (idleCount > 1) StartCoroutine(SwitchIdles());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (graph.IsValid()) graph.Destroy();
    }

    private void Update()
    {
        if (!mixer.IsValid()) return;
        // au repos : petits changements d'orientation, comme quelqu'un qui regarde ailleurs
        if ((waypoints == null || waypoints.Length < 2) && current != walkIndex)
        {
            turnTimer -= Time.deltaTime;
            if (turnTimer <= 0f)
            {
                turnTimer = Random.Range(5f, 12f);
                targetTurn = baseRotation * Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f);
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetTurn, Time.deltaTime * 25f);
        }
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = Mathf.MoveTowards(weights[i], i == current ? 1f : 0f, Time.deltaTime * 2.5f);
            mixer.SetInputWeight(i, weights[i]);
        }
    }

    private Quaternion targetTurn = Quaternion.identity;

    // la tete suit le joueur quand il est proche et devant
    private void LateUpdate()
    {
        if (!lookAtPlayer || headBone == null) return;
        if (player == null || !player.gameObject.activeInHierarchy)
        {
            var cam = Camera.main;
            player = cam != null ? cam.transform : null;
        }
        bool want = false;
        Vector3 dir = Vector3.zero;
        if (player != null && current != walkIndex)
        {
            dir = player.position - headBone.position;
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            want = dir.magnitude < 3.5f && Vector3.Angle(transform.forward, flat) < 100f;
        }
        lookWeight = Mathf.MoveTowards(lookWeight, want ? 1f : 0f, Time.deltaTime * 2f);
        if (lookWeight <= 0f || dir == Vector3.zero) return;
        Quaternion q = Quaternion.FromToRotation(transform.forward, dir.normalized);
        q = Quaternion.RotateTowards(Quaternion.identity, q, 55f);
        headBone.rotation = Quaternion.Slerp(Quaternion.identity, q, lookWeight * 0.85f) * headBone.rotation;
    }

    // tenue aleatoire (mais stable grace a la graine)
    private void ApplySkin()
    {
        skinApplied = true;
        var rng = new System.Random(skinSeed != 0 ? skinSeed : name.GetHashCode());
        Color clothesA = Color.HSVToRGB((float)rng.NextDouble(), 0.25f + 0.45f * (float)rng.NextDouble(), 0.55f + 0.45f * (float)rng.NextDouble());
        Color clothesB = Color.HSVToRGB((float)rng.NextDouble(), 0.15f + 0.35f * (float)rng.NextDouble(), 0.45f + 0.5f * (float)rng.NextDouble());
        Color hair = Hair[rng.Next(Hair.Length)];
        Color skin = Skin[rng.Next(Skin.Length)];
        transform.localScale *= 0.94f + 0.12f * (float)rng.NextDouble();

        var block = new MaterialPropertyBlock();
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            string n = r.name;
            Color c;
            if (n.Contains("Hairstyle") || n.Contains("Mustache")) c = hair;
            else if (n.Contains("Body") || n.Contains("Face")) c = skin;
            else if (n.Contains("Pants") || n.Contains("Skirt") || n.Contains("Shorts") || n.Contains("Shoes")) c = clothesB;
            else c = clothesA;   // veste, chemise, chapeau...
            for (int i = 0; i < r.sharedMaterials.Length; i++)
            {
                r.GetPropertyBlock(block, i);
                block.SetColor("_BaseColor", c);
                r.SetPropertyBlock(block, i);
            }
        }
    }

    private IEnumerator SwitchIdles()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(idleSwitchRange.x, idleSwitchRange.y));
            current = Random.Range(0, idleClips.Length);
        }
    }

    private IEnumerator Wander()
    {
        int i = 0;
        while (true)
        {
            Vector3 target = waypoints[i];
            target.y = transform.position.y;
            current = walkIndex;
            while ((target - transform.position).sqrMagnitude > 0.0025f)
            {
                Vector3 dir = target - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), Time.deltaTime * 5f);
                transform.position = Vector3.MoveTowards(transform.position, target, walkSpeed * Time.deltaTime);
                yield return null;
            }
            if (idleClips != null && idleClips.Length > 0) current = Random.Range(0, idleClips.Length);
            yield return new WaitForSeconds(Random.Range(pauseRange.x, pauseRange.y));
            i = (i + 1) % waypoints.Length;
        }
    }
}

using System.Collections;
using UnityEngine;

// Pilote les mains et le regard du croupier par IK (personnage humanoide + Animator avec "IK Pass").
// Les mains suivent des cibles animees par code ; elles restent dans l'allonge des bras.
[RequireComponent(typeof(Animator))]
public class BlackjackDealer : MonoBehaviour
{
    [Tooltip("Ou les mains se reposent sur la table entre deux gestes.")]
    public Transform rightRest, leftRest;
    [Tooltip("Ou le croupier regarde quand il attend (rempli automatiquement avec la camera du joueur).")]
    public Transform idleLookTarget;

    [Range(0f, 1f)] public float handRotationWeight = 0.6f;

    private Animator anim;
    private Vector3 rightPos, leftPos, lookPos;
    private float rightW = 1f, leftW = 1f;
    private float reachR = 0.55f, reachL = 0.55f;
    private Transform shoulderR, shoulderL;
    private Vector3 lookFocus;
    private bool hasFocus;

    public bool RightBusy { get; private set; }
    public bool LeftBusy { get; private set; }

    private void Awake()
    {
        anim = GetComponent<Animator>();
        shoulderR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        shoulderL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        reachR = ArmLength(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        reachL = ArmLength(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        rightPos = rightRest != null ? rightRest.position : transform.position + transform.forward * 0.3f + Vector3.up;
        leftPos = leftRest != null ? leftRest.position : rightPos;
        lookPos = rightPos;
    }

    private float ArmLength(HumanBodyBones a, HumanBodyBones b, HumanBodyBones c)
    {
        var ta = anim.GetBoneTransform(a); var tb = anim.GetBoneTransform(b); var tc = anim.GetBoneTransform(c);
        if (ta == null || tb == null || tc == null) return 0.55f;
        return Vector3.Distance(ta.position, tb.position) + Vector3.Distance(tb.position, tc.position);
    }

    // Point le plus proche de "p" que la main peut atteindre sans tendre completement le bras.
    public Vector3 Reachable(Vector3 p, bool right)
    {
        Transform s = right ? shoulderR : shoulderL;
        if (s == null) return p;
        float max = (right ? reachR : reachL) * 0.9f;
        Vector3 d = p - s.position;
        if (d.magnitude <= max) return p;
        // on garde la hauteur voulue et on recule horizontalement jusqu'a etre a portee
        float dy = p.y - s.position.y;
        float horiz = Mathf.Sqrt(Mathf.Max(0.01f, max * max - dy * dy));
        Vector3 flat = new Vector3(d.x, 0f, d.z).normalized * horiz;
        return new Vector3(s.position.x + flat.x, p.y, s.position.z + flat.z);
    }

    public Vector3 RightHand => rightPos;
    public Vector3 LeftHand => leftPos;

    public void SetRight(Vector3 p) { rightPos = p; }
    public void SetLeft(Vector3 p) { leftPos = p; }

    // Regarder un point precis (null = revenir au joueur).
    public void LookAt(Vector3? p) { hasFocus = p.HasValue; if (p.HasValue) lookFocus = p.Value; }

    // Deplace une main vers une cible (courbe douce, petit arc vers le haut).
    public IEnumerator MoveHand(bool right, Vector3 target, float duration, float arc = 0.04f)
    {
        if (right) RightBusy = true; else LeftBusy = true;
        target = Reachable(target, right);
        Vector3 start = right ? rightPos : leftPos;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
        {
            float e = Mathf.SmoothStep(0f, 1f, t);
            Vector3 p = Vector3.Lerp(start, target, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * arc);
            if (right) rightPos = p; else leftPos = p;
            yield return null;
        }
        if (right) { rightPos = target; RightBusy = false; } else { leftPos = target; LeftBusy = false; }
    }

    public IEnumerator Rest(bool right, float duration)
    {
        Transform r = right ? rightRest : leftRest;
        if (r != null) yield return MoveHand(right, r.position, duration, 0.02f);
    }

    private void Update()
    {
        Vector3 target = hasFocus ? lookFocus : (idleLookTarget != null ? idleLookTarget.position : PlayerHead());
        lookPos = Vector3.Lerp(lookPos, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
    }

    private static Vector3 PlayerHead()
    {
        Camera best = null;
        foreach (var c in Camera.allCameras) if (best == null || c.depth > best.depth) best = c;
        return best != null ? best.transform.position : Vector3.up * 1.2f;
    }

    private void OnAnimatorIK(int layer)
    {
        // main a plat, doigts vers l'avant du croupier (orientation "T-pose" humanoide tournee de -90 degres)
        Quaternion palmDown = transform.rotation * Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 0f, -15f);
        Quaternion palmDownL = transform.rotation * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 15f);

        anim.SetIKPositionWeight(AvatarIKGoal.RightHand, rightW);
        anim.SetIKRotationWeight(AvatarIKGoal.RightHand, rightW * handRotationWeight);
        anim.SetIKPosition(AvatarIKGoal.RightHand, rightPos);
        anim.SetIKRotation(AvatarIKGoal.RightHand, palmDown);
        anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0.5f);
        anim.SetIKHintPosition(AvatarIKHint.RightElbow, transform.position + transform.right * 0.45f + Vector3.up * 0.9f);

        anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, leftW);
        anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, leftW * handRotationWeight);
        anim.SetIKPosition(AvatarIKGoal.LeftHand, leftPos);
        anim.SetIKRotation(AvatarIKGoal.LeftHand, palmDownL);
        anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0.5f);
        anim.SetIKHintPosition(AvatarIKHint.LeftElbow, transform.position - transform.right * 0.45f + Vector3.up * 0.9f);

        anim.SetLookAtWeight(1f, 0.15f, 0.8f, 0.6f, 0.5f);
        anim.SetLookAtPosition(lookPos);
    }
}

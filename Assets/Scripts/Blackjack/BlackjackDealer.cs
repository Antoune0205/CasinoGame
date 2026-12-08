using System.Collections;
using UnityEngine;

// Drives the dealer's hands and gaze with IK (humanoid character + Animator with "IK Pass").
// The hands follow targets animated by code; they stay within arm's reach.
[RequireComponent(typeof(Animator))]
public class BlackjackDealer : MonoBehaviour
{
    [Tooltip("Where the hands rest on the table between two gestures.")]
    public Transform rightRest, leftRest;
    [Tooltip("Where the dealer looks while waiting (filled in automatically with the player's camera).")]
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

    // Closest point to "p" that the hand can reach without fully stretching the arm.
    public Vector3 Reachable(Vector3 p, bool right)
    {
        Transform s = right ? shoulderR : shoulderL;
        if (s == null) return p;
        float max = (right ? reachR : reachL) * 0.9f;
        Vector3 d = p - s.position;
        if (d.magnitude <= max) return p;
        // keep the wanted height and move back horizontally until it is within reach
        float dy = p.y - s.position.y;
        float horiz = Mathf.Sqrt(Mathf.Max(0.01f, max * max - dy * dy));
        Vector3 flat = new Vector3(d.x, 0f, d.z).normalized * horiz;
        return new Vector3(s.position.x + flat.x, p.y, s.position.z + flat.z);
    }

    public Vector3 RightHand => rightPos;
    public Vector3 LeftHand => leftPos;

    public void SetRight(Vector3 p) { rightPos = p; }
    public void SetLeft(Vector3 p) { leftPos = p; }

    // Look at a given point (null = back to the player).
    public void LookAt(Vector3? p) { hasFocus = p.HasValue; if (p.HasValue) lookFocus = p.Value; }

    // Moves a hand towards a target (smooth curve, small upward arc).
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
        // flat hand, fingers towards the dealer's front (humanoid "T-pose" orientation turned by -90 degrees)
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

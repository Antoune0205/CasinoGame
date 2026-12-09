using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A text panel made to be read in a headset: world-space canvas, dark background, big bold text,
// placed at a comfortable distance in front of the eyes and always turned towards them.
// Used by the table menu, the table messages and the ATM. 1 canvas unit = 1 mm.
public class ReadablePanel : MonoBehaviour
{
    private RectTransform rect;
    private Image background;
    private TextMeshProUGUI label;
    private float width;
    private Vector3 offset;        // x: right, y: up, z: forward (metres, relative to the eyes)

    public static ReadablePanel Create(string name, float widthMm, float fontMm, Vector3 offsetFromEyes, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var p = go.AddComponent<ReadablePanel>();
        p.width = widthMm;
        p.offset = offsetFromEyes;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50;
        p.rect = (RectTransform)go.transform;
        p.rect.localScale = Vector3.one * 0.001f;

        p.background = go.AddComponent<Image>();
        p.background.color = new Color(0.03f, 0.03f, 0.06f, 0.88f);
        p.background.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        p.label = textGo.AddComponent<TextMeshProUGUI>();
        p.label.fontSize = fontMm;
        p.label.fontStyle = FontStyles.Bold;
        p.label.alignment = align;
        p.label.color = Color.white;
        p.label.richText = true;
        p.label.raycastTarget = false;
        p.label.textWrappingMode = TextWrappingModes.Normal;
        var tr = (RectTransform)textGo.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(24f, 18f);
        tr.offsetMax = new Vector2(-24f, -18f);
        go.SetActive(false);
        return p;
    }

    public float MinY = float.NegativeInfinity;   // never below this height (e.g. the table top)

    public void Show(string text)
    {
        if (string.IsNullOrEmpty(text)) { Hide(); return; }
        bool first = !gameObject.activeSelf;
        gameObject.SetActive(true);
        label.text = text;
        // height follows the text
        Vector2 pref = label.GetPreferredValues(text, width - 48f, 0f);
        rect.sizeDelta = new Vector2(width, pref.y + 36f);
        Follow(first);
    }

    // fixed panel (doesn't move with the head): placed once at a given spot, turned to the given rotation
    public void ShowAt(string text, Vector3 position, Quaternion rotation)
    {
        if (string.IsNullOrEmpty(text)) { Hide(); return; }
        gameObject.SetActive(true);
        label.text = text;
        Vector2 pref = label.GetPreferredValues(text, width - 48f, 0f);
        rect.sizeDelta = new Vector2(width, pref.y + 36f);
        transform.SetPositionAndRotation(position, rotation);
    }

    public void Hide() { if (gameObject.activeSelf) gameObject.SetActive(false); }

    private void Follow(bool snap)
    {
        var head = VrComfort.Head();
        if (head == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 target = head.position + fwd * offset.z + Vector3.up * offset.y + right * offset.x;
        if (target.y < MinY) target.y = MinY;
        // follows the head slowly (no shaking), jumps when it gets far
        if (snap || (transform.position - target).sqrMagnitude > 0.6f * 0.6f) transform.position = target;
        else transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * 3f);
        transform.rotation = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
    }
}

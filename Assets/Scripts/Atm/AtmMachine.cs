using System.Text;
using TMPro;
using UnityEngine;

// The ATM in the ATM room: the player chooses how many chips of each type,
// then BUY takes the money from the account and gives the chips. EXIT goes back to the casino.
public class AtmMachine : MonoBehaviour
{
    [SerializeField] private TextMeshPro screen;      // big screen
    public TextMeshPro Screen => screen;
    [SerializeField] private AudioSource keyAudio;    // key beeps (spatial)
    [SerializeField] private AudioSource resultAudio; // success / error sound (spatial)
    [SerializeField] private AudioClip successClip;   // e.g. a chime

    private int[] order;
    private string message = "Choose your chips with + and -";
    private bool messageIsError;
    private AudioClip beep, error;

    private void Awake()
    {
        order = new int[CasinoBank.ChipTypes];
        beep = Tone("Beep", 1200f, 0.08f, 0.25f);
        error = Tone("Error", 180f, 0.35f, 0.35f);
    }

    private void OnEnable() { CasinoBank.Changed += Refresh; Refresh(); }

    // ------------------------------------------------------------------ controller / keyboard (no need to reach the keys)
    // Stick (or arrows) left/right: choose a chip type (last line = VIP chip); up/down: + / - (up on VIP = buy it).
    // A / Enter: BUY.  B / Backspace: EXIT.
    private int selected;
    private float stickCooldown;
    private bool lastA, lastB;

    private void Update()
    {
        int dx = 0, dy = 0;
        bool buy = false, exit = false;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.leftArrowKey.wasPressedThisFrame) dx = -1;
            if (kb.rightArrowKey.wasPressedThisFrame) dx = 1;
            if (kb.upArrowKey.wasPressedThisFrame) dy = 1;
            if (kb.downArrowKey.wasPressedThisFrame) dy = -1;
            buy = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            exit = kb.backspaceKey.wasPressedThisFrame;
        }
        var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (right.isValid)
        {
            right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool a);
            right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b);
            if (a && !lastA) buy = true;
            if (b && !lastB) exit = true;
            lastA = a; lastB = b;
            stickCooldown -= Time.deltaTime;
            if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 st) && stickCooldown <= 0f)
            {
                if (Mathf.Abs(st.x) > 0.7f) { dx = st.x > 0f ? 1 : -1; stickCooldown = 0.3f; }
                else if (Mathf.Abs(st.y) > 0.7f) { dy = st.y > 0f ? 1 : -1; stickCooldown = 0.3f; }
            }
        }

        if (dx != 0) { selected = (selected + dx + order.Length + 1) % (order.Length + 1); PlayKey(false); Refresh(); }
        if (dy != 0)
        {
            if (selected == order.Length) { if (dy > 0) BuyVip(); }
            else ChangeOrder(selected, dy);
        }
        if (buy) Buy();
        if (exit) Exit();
    }
    private void OnDisable() { CasinoBank.Changed -= Refresh; }

    private int OrderTotal()
    {
        int total = 0;
        for (int i = 0; i < order.Length; i++) total += order[i] * CasinoBank.ChipValues[i];
        return total;
    }

    // + / - on a chip type.
    public void ChangeOrder(int type, int delta)
    {
        if (type < 0 || type >= order.Length) return;

        if (delta > 0 && OrderTotal() + CasinoBank.ChipValues[type] > CasinoBank.Account)
        {
            Say("Not enough money in your account!", true);   // can't order more than the balance
        }
        else if (delta < 0 && order[type] == 0)
        {
            Say("You have no " + CasinoBank.ChipNames[type] + " chips in your order.", true);
        }
        else
        {
            order[type] += delta;
            Say("Total: " + OrderTotal() + " $", false);
        }
    }

    public void Buy()
    {
        int total = OrderTotal();
        if (total == 0)
        {
            Say("Choose some chips first.", true);
        }
        else if (total > CasinoBank.Account)
        {
            Say("Not enough money in your account!", true);
        }
        else if (CasinoBank.BuyChips(order))
        {
            order = new int[CasinoBank.ChipTypes];
            Say("Done! " + total + " $ exchanged for chips.", false);
            if (resultAudio != null && successClip != null) resultAudio.PlayOneShot(successClip);
            return;   // the success sound replaces the beep
        }
    }

    // VIP chip: one at a time, paid from the account. It waits next to you when you go back to the casino.
    public void BuyVip()
    {
        if (CasinoBank.HasVipChip) { Say("You already have a VIP chip. Give it to the barman!", true); return; }
        if (CasinoBank.Account < CasinoBank.VipChipPrice) { Say("Not enough money for the VIP chip (" + CasinoBank.VipChipPrice + " $).", true); return; }
        CasinoBank.BuyVipChip();
        Say("VIP chip bought! Take it to the barman for a special drink...", false);
    }

    public void Clear()
    {
        order = new int[CasinoBank.ChipTypes];
        Say("Order cleared.", false);
    }

    public void Exit()
    {
        PlayKey(false);
        AtmTravel.ExitAtm();
    }

    private void Say(string text, bool isError)
    {
        message = text;
        messageIsError = isError;
        PlayKey(isError);
        Refresh();
    }

    private void PlayKey(bool isError)
    {
        var src = isError ? (resultAudio != null ? resultAudio : keyAudio) : keyAudio;
        if (src != null) src.PlayOneShot(isError ? error : beep);
    }

    private void Refresh()
    {
        if (screen == null || order == null) return;
        var sb = new StringBuilder();
        sb.Append("<size=120%><b>CASINO ATM</b></size>\n");
        sb.Append("Account balance: <color=#7CFC7C><b>").Append(CasinoBank.Account).Append(" $</b></color>")
          .Append("     Chips you own: <b>").Append(CasinoBank.Credits).Append(" $</b>\n\n");
        sb.Append("<mspace=0.6em>");   // aligned columns
        sb.Append("<b>Chip        Value   You own    Order</b>\n");
        for (int i = 0; i < order.Length; i++)
        {
            sb.Append(i == selected ? "<color=#FFD24A>> " : "  ")
              .Append(CasinoBank.ChipNames[i].PadRight(8))
              .Append((CasinoBank.ChipValues[i] + " $").PadLeft(7))
              .Append(CasinoBank.ChipCount(i).ToString().PadLeft(10))
              .Append(order[i] > 0 ? ("<color=#FFD24A>" + ("x" + order[i]).PadLeft(9) + "</color>") : "-".PadLeft(9))
              .Append(i == selected ? "</color>" : "")
              .Append('\n');
        }
        sb.Append("</mspace>");
        sb.Append(selected == order.Length ? "<color=#FFD24A>> </color>" : "").Append("VIP chip (" + CasinoBank.VipChipPrice + " $): ").Append(CasinoBank.HasVipChip ? "<color=#FFD24A><b>OWNED</b></color>" : "-").Append('\n');
        sb.Append("\nOrder total: <b>").Append(OrderTotal()).Append(" $</b>\n");
        sb.Append(messageIsError ? "<color=#FF6060>" : "<color=#FFFFFF>").Append(message).Append("</color>");
        sb.Append("\n<size=70%><color=#A0A0B0>Stick / arrows: choose and +/-   A / Enter: BUY   B / Backspace: EXIT</color></size>");
        screen.text = sb.ToString();
    }

    // Small generated sound (no audio file needed).
    private static AudioClip Tone(string name, float freq, float seconds, float volume)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * seconds);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float env = Mathf.Min(1f, i / 200f) * Mathf.Min(1f, (n - i) / 400f);   // no "click"
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * volume * env;
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

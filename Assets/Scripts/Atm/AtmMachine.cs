using System.Text;
using TMPro;
using UnityEngine;

// The ATM in the ATM room: the player chooses how many chips of each type,
// then BUY takes the money from the account and gives the chips. EXIT goes back to the casino.
public class AtmMachine : MonoBehaviour
{
    [SerializeField] private TextMeshPro screen;      // big screen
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
            sb.Append(CasinoBank.ChipNames[i].PadRight(10))
              .Append((CasinoBank.ChipValues[i] + " $").PadLeft(7))
              .Append(CasinoBank.ChipCount(i).ToString().PadLeft(10))
              .Append(order[i] > 0 ? ("<color=#FFD24A>" + ("x" + order[i]).PadLeft(9) + "</color>") : "-".PadLeft(9))
              .Append('\n');
        }
        sb.Append("</mspace>");
        sb.Append("VIP chip (" + CasinoBank.VipChipPrice + " $): ").Append(CasinoBank.HasVipChip ? "<color=#FFD24A><b>OWNED</b></color>" : "-").Append('\n');
        sb.Append("\nOrder total: <b>").Append(OrderTotal()).Append(" $</b>\n");
        sb.Append(messageIsError ? "<color=#FF6060>" : "<color=#FFFFFF>").Append(message).Append("</color>");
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

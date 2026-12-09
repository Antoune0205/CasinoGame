using UnityEngine;

// One 3D key of the ATM (+ / - for a chip type, or an action).
// The poke button calls Press().
public class AtmKey : MonoBehaviour
{
    public enum KeyAction { AddChip, RemoveChip, Buy, Clear, Exit, BuyVip }

    [SerializeField] private AtmMachine machine;
    [SerializeField] private KeyAction action;
    [SerializeField] private int chipType;   // used by AddChip / RemoveChip

    public void Setup(AtmMachine m, KeyAction a, int type)
    {
        machine = m;
        action = a;
        chipType = type;
    }

    [ContextMenu("Press")]
    public void Press()
    {
        if (machine == null) return;
        switch (action)
        {
            case KeyAction.AddChip: machine.ChangeOrder(chipType, +1); break;
            case KeyAction.RemoveChip: machine.ChangeOrder(chipType, -1); break;
            case KeyAction.Buy: machine.Buy(); break;
            case KeyAction.Clear: machine.Clear(); break;
            case KeyAction.Exit: machine.Exit(); break;
            case KeyAction.BuyVip: machine.BuyVip(); break;
        }
    }
}

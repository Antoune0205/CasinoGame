using System;
using UnityEngine;

// Portefeuille partage par toutes les machines et tables (credits du joueur).
public static class CasinoBank
{
    public static int Credits { get; private set; } = 1000;
    public static event Action Changed;

    public static bool TryBet(int amount)
    {
        if (Credits < amount) return false;
        Credits -= amount;
        Changed?.Invoke();
        return true;
    }

    public static void Win(int amount)
    {
        Credits += amount;
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { Credits = 1000; Changed = null; }
}

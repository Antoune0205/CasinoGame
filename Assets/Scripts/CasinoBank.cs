using System;
using UnityEngine;

// The player's money, shared by all scenes (static class: survives scene changes).
//  - Account: money in the bank account (withdrawn at the ATM).
//  - Chips:   number of chips of each type. Credits = total chip value, used by the games.
public static class CasinoBank
{
    // Chip types (same colours/values as the casino chips).
    public static readonly int[] ChipValues = { 1, 5, 10, 25, 100 };
    public static readonly string[] ChipNames = { "White", "Red", "Blue", "Green", "Black" };
    public static int ChipTypes => ChipValues.Length;

    public const int StartAccount = 1000;   // money in the account at the start
    public const int StartChipValue = 0;    // extra chip value at the start, on top of StartChipsEach
    public const int StartChipsEach = 1;    // chips of each colour at the start (1 white, 1 red, 1 blue, 1 green, 1 black = 141 $)

    public static int Account { get; private set; } = StartAccount;
    private static int[] chips = StartChips();

    private static int[] StartChips()
    {
        var c = new int[ChipValues.Length];
        for (int i = 0; i < c.Length; i++) c[i] = StartChipsEach;
        return c;
    }

    public static event Action Changed;

    // VIP chip: bought at the ATM, given to the barman for the "VIP Special" drink.
    public const int VipChipPrice = 200;
    public static bool HasVipChip { get; private set; }

    public static bool BuyVipChip()
    {
        if (HasVipChip || Account < VipChipPrice) return false;
        Account -= VipChipPrice;
        HasVipChip = true;
        Changed?.Invoke();
        return true;
    }

    public static void UseVipChip()
    {
        HasVipChip = false;
        Changed?.Invoke();
    }

    public static int ChipCount(int type) => chips[type];

    // Total value of the player's chips (what the games call "Credits").
    public static int Credits
    {
        get
        {
            int total = 0;
            for (int i = 0; i < chips.Length; i++) total += chips[i] * ChipValues[i];
            return total;
        }
    }

    // ATM: takes the order's value from the account and gives the chips.
    public static bool BuyChips(int[] order)
    {
        int total = 0;
        for (int i = 0; i < chips.Length; i++) total += Mathf.Max(0, order[i]) * ChipValues[i];
        if (total <= 0 || total > Account) return false;

        Account -= total;
        for (int i = 0; i < chips.Length; i++) chips[i] += Mathf.Max(0, order[i]);
        Changed?.Invoke();
        return true;
    }

    // Games: pays a bet with the smallest chips first, giving change if needed.
    public static bool TryBet(int amount)
    {
        if (amount <= 0) return true;
        if (Credits < amount) return false;

        int remaining = amount;
        for (int i = 0; i < chips.Length && remaining > 0; i++)
        {
            while (chips[i] > 0 && remaining > 0)
            {
                chips[i]--;
                remaining -= ChipValues[i];
            }
        }
        if (remaining < 0) AddChips(-remaining);   // change
        Changed?.Invoke();
        return true;
    }

    // Games with physical chips (roulette): takes exactly these chips (counts per chip type), no change given.
    public static bool TakeChips(int[] counts)
    {
        if (counts == null || counts.Length != chips.Length) return false;
        for (int i = 0; i < chips.Length; i++) if (counts[i] < 0 || counts[i] > chips[i]) return false;
        for (int i = 0; i < chips.Length; i++) chips[i] -= counts[i];
        Changed?.Invoke();
        return true;
    }

    // Games: winnings paid in chips (largest first).
    public static void Win(int amount)
    {
        if (amount <= 0) return;
        AddChips(amount);
        Changed?.Invoke();
    }

    private static void AddChips(int amount)
    {
        for (int i = chips.Length - 1; i >= 0 && amount > 0; i--)
        {
            int n = amount / ChipValues[i];
            chips[i] += n;
            amount -= n * ChipValues[i];
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Account = StartAccount;
        chips = StartChips();
        AddChips(StartChipValue);
        HasVipChip = false;
        Changed = null;
    }
}

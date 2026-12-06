using _Code.Infrastructure.CloseUps.Views;
using _Code.Infrastructure.Consumables;

namespace Ninah.Native;

internal static class FridgeInteraction {
    public static bool Allowed(EConsumable item, int dayActions, bool killed) => item switch {
        EConsumable.Bobeer => dayActions != 0,
        EConsumable.Coffee or EConsumable.Enerjeka or EConsumable.Mushroom => true,
        EConsumable.Cockroach => !killed,
        _ => false
    };

    public static bool KilledBefore(FridgeCloseUpView fridge, EConsumable item) =>
        item == EConsumable.Cockroach && fridge._cockroach._isKilled;

    public static bool Effect(FridgeCloseUpView fridge, FridgeItemView bound, EConsumable item, bool accepted, bool killedBefore) =>
        item == EConsumable.Cockroach
            ? fridge._cockroach._fridgeItemView == bound && !killedBefore && fridge._cockroach._isKilled
            : accepted;
}

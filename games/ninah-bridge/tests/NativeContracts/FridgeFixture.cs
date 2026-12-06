namespace _Code.Infrastructure.Consumables {
    enum EConsumable { Bobeer, Cigarette, Coffee, Enerjeka, Pills, Mushroom, Cockroach = 100 }
}

namespace _Code.Infrastructure.CloseUps.Views {
    using _Code.Infrastructure.Consumables;

    sealed class FridgeItemView { public EConsumable ItemType; }
    sealed class Cockroach {
        public bool _isKilled;
        public FridgeItemView _fridgeItemView = null!;
        public void Kill() { if (!_isKilled) _isKilled = true; }
    }
    sealed class FridgeCloseUpView {
        public Cockroach _cockroach = null!;
        public bool OnItemUsed(EConsumable item, bool foodAccepted) {
            if (item == EConsumable.Cockroach) { _cockroach.Kill(); return false; }
            return foodAccepted;
        }
    }
}

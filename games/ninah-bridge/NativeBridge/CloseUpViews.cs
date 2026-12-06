using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using _Code.Infrastructure.CloseUps;
using _Code.Infrastructure.CloseUps.Views;
using _Code.Infrastructure.CloseUps.Views.Phone;
using _Code.Infrastructure.Consumables;
using _Code.Infrastructure.CloseUps.Views.Radio;
using _Code.Infrastructure.CloseUps.Views.Phone.Pins;

namespace Ninah.Native;

internal sealed class CloseUpViews {
    FridgeCloseUpView? hoveredFridge;
    FridgeItemView? hoveredItem;
    FridgeCloseUpView? catalogFridge;
    readonly VisibleInventory catalog = new();
    FridgeItemView? inspectingItem;
    double inspectionStarted;
    bool stopped;
    public bool Inspecting { get; private set; }
    public RadioCloseUpView? ListeningRadio { get; set; }
    public bool RadioPlaybackFinished { get; set; }
    public bool RadioTuningStarted { get; set; }
    public long RadioLineGeneration { get; set; }
    public bool CanAutoTune(ACloseUpView? view) => view?.TryCast<RadioCloseUpView>() is { } radio &&
        RadioTuner.Ready(radio) && !RadioTuningStarted;
    public string? Progress => ListeningRadio != null && Visibility.Visible(ListeningRadio._fill) && !RadioPlaybackFinished
        ? "radio-playback:" + Math.Floor(ListeningRadio._fill.fillAmount * 100) : null;
    static bool Shown(Component? view) => view != null && view.gameObject.scene.IsValid() && view.gameObject.activeInHierarchy;

    public object Diagnostics() {
        var rows = new List<object>();
        foreach (var view in Resources.FindObjectsOfTypeAll<ACloseUpView>()) {
            if (view == null || !view.gameObject.scene.IsValid()) continue;
            rows.Add(new { type = view.GetIl2CppType().Name, active = view.gameObject.activeInHierarchy,
                enabled = view.enabled, entered = view.IsEntered, changing = view._isChangingState, can_leave = view.CanLeave });
        }
        return rows;
    }

    public static ACloseUpView? Current(Func<Component?, bool>? presented = null) {
        ACloseUpView? result = null;
        foreach (var view in Resources.FindObjectsOfTypeAll<ACloseUpView>()) {
            if (view == null || !view.gameObject.scene.IsValid()) continue;
            if (presented != null && !presented(view)) continue;
            // The native opening transition starts before the closeup object is activated.
            if (!view._isChangingState && (!Shown(view) || !view.IsEntered)) continue;
            if (result != null && result != view) throw new InvalidOperationException("AMBIGUOUS_CLOSEUP_VIEW");
            result = view;
        }
        return result;
    }
    public static bool Ready(ACloseUpView view) => Shown(view) && view.IsEntered && !view._isChangingState;
    public static bool CanLeave(ACloseUpView view) {
        if (!Ready(view) || !view.CanLeave) return false;
        // Phone.Hide has a separate guard; inherited CanLeave stays true during Calling.
        var phone = view.TryCast<PhoneCloseUpView>();
        return phone == null || phone._canLeave && !phone.IsAnimating;
    }
    public bool Busy(ACloseUpView view) {
        var phone = view.TryCast<PhoneCloseUpView>();
        return phone != null && (phone.IsAnimating || phone._phoneState == EPhoneState.Calling) ||
            view == ListeningRadio;
    }
    static bool Topmost(Component owner, Graphic graphic) {
        var events = EventSystem.current;
        if (events == null) return false;
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        events.RaycastAll(new PointerEventData(events) { position = Visibility.Clip(graphic).center }, hits);
        return hits.Count > 0 && (hits[0].gameObject == owner.gameObject || hits[0].gameObject.transform.IsChildOf(owner.transform));
    }
    public void ClearHover() {
        var item = hoveredItem;
        var fridge = hoveredFridge;
        hoveredItem = null; hoveredFridge = null;
        if (Shown(item)) item!.OnUnhover();
        if (Shown(fridge)) fridge!.OnPointerExited();
    }
    public void Inspect(FridgeCloseUpView fridge, FridgeItemView item) {
        ClearHover();
        hoveredFridge = fridge; hoveredItem = item;
        item.OnHover();
    }
    public void InvalidateCatalog() { catalog.Invalidate(); inspectingItem = null; }
    public void Leave() {
        ClearHover(); catalog.Clear(); catalogFridge = null; inspectingItem = null; Inspecting = false;
    }
    public void Stop() { stopped = true; Leave(); }
    public void Resume() { stopped = false; }
    public void LeavePresentation() { Leave(); ListeningRadio = null; RadioTuningStarted = false; RadioPlaybackFinished = false; }
    public void RefreshHover(FridgeCloseUpView fridge) {
        if (fridge != hoveredFridge) return;
        if (!Ready(fridge) || !Shown(hoveredItem)) { ClearHover(); return; }
        var text = hoveredItem!.GotTexts.Invoke();
        fridge.OnPointerEntered(text.Item1, text.Item2, text.Item3, hoveredItem.ItemType);
    }
    public bool TooltipReady(FridgeCloseUpView fridge, FridgeItemView item) =>
        fridge == hoveredFridge && item == hoveredItem && Visibility.Text(fridge._nameText, "label") is { complete: true } &&
        Visibility.Text(fridge._gameplayDescriptionText, "label") is not { complete: false } &&
        Visibility.Text(fridge._narrativeDescriptionText, "label") is not { complete: false };

    public List<PlayerStateItem> UnseenInventory(string status = "not_visible") => new() {
        new("当前可见冰箱物品", status, "当前冰箱界面", key: "fridge-total") };

    public void Read(ACloseUpView view, List<TargetDescriptor> targets, Dictionary<string, ViewBinding> bindings,
        Action<TMP_Text?, string> addText, List<TextBlock> texts, List<PlayerStateItem> resources) {
        var fridge = view.TryCast<FridgeCloseUpView>();
        var phone = view.TryCast<PhoneCloseUpView>();
        var radio = view.TryCast<RadioCloseUpView>();
        if (fridge == null) foreach (var text in view.GetComponentsInChildren<TMP_Text>(false))
            if (radio == null || text != radio._messageBox) addText(text, "label");
        if (radio != null) {
            addText(radio._messageBox, "subtitle");
            string key = "radio:" + radio.GetInstanceID();
            targets.Add(new TargetDescriptor(key, "调谐并收听广播", RadioTuner.Ready(radio) && !RadioTuningStarted));
            bindings[key] = new ViewBinding(key, () => RadioTuner.Ready(radio) && !RadioTuningStarted, null, "radio_listen", Radio: radio);
            if (Visibility.Visible(radio._radioKnobController._image)) texts.Add(new TextBlock("label",
                "可见旋钮位置：" + Math.Round(radio._radioKnobController.Value * 100) + "%", true));
        } else ListeningRadio = null;
        if (phone != null) {
            string key = "phone:" + phone.GetInstanceID();
            targets.Add(new TargetDescriptor(key, "拨打电话（输入完整号码）", PhoneDial.Ready(phone)));
            bindings[key] = new ViewBinding(key, () => PhoneDial.Ready(phone), null, "phone", Phone: phone);
            if (Ready(phone) && phone._phonePinController != null) foreach (var pin in phone._phonePinController.GetComponentsInChildren<PhonePinView>(false)) {
                if (!Visibility.Active(pin) || pin._pinMeshRenderer == null || !pin._pinMeshRenderer.isVisible) continue;
                var numberText = Visibility.Text(pin._numberText, "label");
                if (numberText == null) continue;
                addText(pin._numberText, "label");
                var nameText = pin._nameText?.GetComponent<TMP_Text>();
                addText(nameText, "label");
                string number = new(numberText.text.Where(value => value >= '0' && value <= '9').ToArray());
                if (!numberText.complete || number.Length != 6) continue;
                string pinKey = "visible-phone-number:" + pin.GetInstanceID();
                bool Available() => PhoneDial.Ready(phone) && Visibility.Active(pin) && pin._pinMeshRenderer.isVisible &&
                    Visibility.Text(pin._numberText, "label")?.text == numberText.text;
                string label = Visibility.Text(nameText, "label")?.text ?? "当前可见号码";
                targets.Add(new TargetDescriptor(pinKey, "拨打：" + label + "（" + numberText.text + "）", Available(), Visibility.Bounds(pin._numberText)));
                bindings[pinKey] = new ViewBinding(pinKey, Available, null, "phone_number", Phone: phone, VisiblePhoneNumber: number);
            }
        }
        foreach (var button in view.GetComponentsInChildren<Button>(false)) {
            var graphic = button.targetGraphic;
            if (!Visibility.Visible(graphic)) continue;
            bool Available() => Ready(view) && Visibility.Visible(graphic) && button.IsActive() && button.IsInteractable() && Topmost(button, graphic);
            string key = "closeup-button:" + button.GetInstanceID();
            string label = Visibility.Text(button.GetComponentInChildren<TMP_Text>(), "label")?.text ?? "当前可见按钮";
            if (!AccessPolicy.MenuAction(label)) continue;
            targets.Add(new TargetDescriptor(key, label, Available(), Visibility.Bounds(graphic)));
            bindings[key] = new ViewBinding(key, Available, () => button.OnSubmit(new BaseEventData(EventSystem.current)), "ui_button", UiButton: button);
        }
        if (fridge == null) { Leave(); return; }
        resources.Clear();
        resources.Add(new("当前可见冰箱物品", "not_observed", "当前冰箱界面", key: "fridge:" + fridge.GetInstanceID() + ":total"));
        if (!Ready(fridge) || stopped) return;
        if (catalogFridge != fridge) { Leave(); catalogFridge = fridge; }
        var visible = new List<FridgeItemView>();
        bool renderedItems = false;
        foreach (var item in fridge.GetComponentsInChildren<FridgeItemView>(false)) {
            if (item.ItemType == EConsumable.Kombucha) continue;
            if (item.ItemType == EConsumable.Cockroach && fridge._cockroach._isKilled) continue;
            var graphic = item.GetComponent<Graphic>();
            if (!Visibility.Visible(graphic) || item.GotTexts == null) continue;
            renderedItems = true;
            if (Topmost(item, graphic)) visible.Add(item);
        }
        // Native use animations temporarily suppress all item raycasts while their images remain rendered.
        if (renderedItems && visible.Count == 0) {
            Inspecting = true;
            return;
        }
        catalog.Sync(visible.Select(item => new InventoryViewItem(item.GetInstanceID(), (int)item.ItemType)).ToList());
        if (catalog.NextKind is int nextKind) {
            Inspecting = true;
            var item = visible.First(item => (int)item.ItemType == nextKind);
            if (inspectingItem != item) {
                Inspect(fridge, item); inspectingItem = item; inspectionStarted = Time.realtimeSinceStartupAsDouble;
                return;
            }
            if (!TooltipReady(fridge, item)) {
                if (Time.realtimeSinceStartupAsDouble - inspectionStarted > 2) throw new InvalidOperationException("FRIDGE_TOOLTIP_NOT_READY");
                return;
            }
            var details = new List<TextBlock>();
            foreach (var label in new TMP_Text[] { fridge._narrativeDescriptionText, fridge._gameplayDescriptionText }) {
                var text = Visibility.Text(label, "label");
                if (text != null) details.Add(text);
            }
            catalog.Remember(nextKind, new InventoryHint(Visibility.Text(fridge._nameText, "label")!.text, details));
            inspectingItem = null;
            if (catalog.NextKind != null) return;
            ClearHover();
        }
        Inspecting = false;
        resources.Clear();
        resources.Add(new("当前可见冰箱物品", "visible", "当前冰箱界面", visible.Count, "份", key: "fridge:" + fridge.GetInstanceID() + ":total"));
        foreach (var group in visible.GroupBy(item => (int)item.ItemType)) {
            var item = group.First();
            var hint = catalog.Hint(group.Key);
            resources.Add(new(hint.Name, "visible", "当前冰箱界面", group.Count(), "份", key: "fridge:" + fridge.GetInstanceID() + ":" + group.Key));
            texts.Add(new TextBlock("label", "已查看：" + hint.Name + "（可见 " + group.Count() + " 份）\n" +
                string.Join("\n", hint.Texts.Select(text => text.text)), hint.Texts.All(text => text.complete)));
            var graphic = item.GetComponent<Graphic>();
            string useKey = "fridge-use:" + item.GetInstanceID();
            bool Usable() => Ready(fridge) && Visibility.Visible(graphic) && Topmost(item, graphic) && fridge._canUseItems &&
                FridgeInteraction.Allowed(item.ItemType, fridge._dayNightController.DayActions,
                    item.ItemType == EConsumable.Cockroach && fridge._cockroach._isKilled);
            if (!Usable()) continue;
            targets.Add(new TargetDescriptor(useKey, "使用：" + hint.Name, Usable(), Visibility.Bounds(graphic)));
            bindings[useKey] = new ViewBinding(useKey, Usable, item.Use, "fridge_use", Fridge: fridge, FridgeItem: item);
        }
    }
}

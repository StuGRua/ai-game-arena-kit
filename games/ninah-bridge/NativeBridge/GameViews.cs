using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yarn.Unity;
using _Code.DialogSystem;
using _Code.Infrastructure.Rooms;
using _Code.Infrastructure.ActionableObjects;
using _Code.Infrastructure;
using _Code.Menues;
using _Code.Menues.HUD;
using _Code.Player;
using _Code.Rooms;
using _Code.Infrastructure.MainMenu;
using _Code.Infrastructure._NINAH__Endings.View;
using _Code.Infrastructure.CloseUps;
using _Code.Infrastructure.CloseUps.Views;
using _Scripts.Raycast;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using _Code.Utils.UI.Popup;
using _Code.Infrastructure.Pause;
using _Code.ActionObjects.LookAtObject;
using _Code.Infrastructure.TriggerObjects;

namespace Ninah.Native;

internal sealed record ViewBinding(string Key, Func<bool> Available, Action? Submit,
    string Kind, OptionView? Option = null, AActionableObjectView? Actionable = null,
    FridgeCloseUpView? Fridge = null, FridgeItemView? FridgeItem = null,
    _Code.Infrastructure.CloseUps.Views.Phone.PhoneCloseUpView? Phone = null,
    _Code.Infrastructure.CloseUps.Views.Radio.RadioCloseUpView? Radio = null, Button? UiButton = null, string? VisiblePhoneNumber = null,
    AInteractableObject? Interactable = null, ATriggerObject? Trigger = null,
    PlayerController? TriggerPlayer = null, Collider? TriggerCollider = null, bool ExitTrigger = false, UIButton? RoomButton = null);
internal sealed record ViewState(StateDescription Description, Dictionary<string, ViewBinding> Bindings,
    FakeDialogRunner? Runner, InputHandling? Input, AActionableObjectView? ActiveActionable, EndingView? IntroMovie = null,
    ACloseUpView? CloseUp = null, CalendarInteractable? Calendar = null, Action? BackAction = null);

internal sealed class GameViews {
    public readonly VisitorTransitionGate VisitorTransitions = new();
    readonly PersonRegistry people = new();
    readonly AgentBindings agentBindings = new();
    readonly StartupLocalization startupLocalization = new();
    public string? AutomaticProgress { get; set; }
    public string? KnownCharacter(int key) => people.Known(key);
    public object OperatorCharacterBindings() => people.OperatorBindings();
    public object OperatorWorldInputs() => new {
        rays = Resources.FindObjectsOfTypeAll<RaycastSource>().Where(Presentation.Contains).Select(source => new {
            id = source.GetInstanceID(), target = source.Target?.GetInstanceID(),
            target_type = source.Target?.GetIl2CppType().Name }).ToArray(),
        hints = Resources.FindObjectsOfTypeAll<OpenRoomView>().Where(Visibility.Active).Select(hint => new {
            shown = hint._isShowing, subject = Visibility.Text(hint._subjectText, "label"),
            action = Visibility.Text(hint._actionText, "label") }).ToArray(),
    };
    bool newGameUsed;
    bool gameBecamePlayable;
    public long DialogueGeneration { get; set; }
    public CloseUpViews CloseUps { get; } = new();
    public Presentation Presentation { get; } = new();
    public List<TextBlock> RenderedTexts { get; } = new();

    public object OperatorRoomInputs() {
        var rows = new List<object>();
        foreach (var room in Active<RoomDisplayer>()) {
            if (!room._isOpened) continue;
            foreach (var button in room.GetComponentsInChildren<UIButton>(false)) {
                var graphic = button._image;
                if (!Visibility.Visible(graphic)) continue;
                var point = Visibility.Clip(graphic).center;
                var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
                room._raycaster.Raycast(new PointerEventData(room._eventSystem) { position = point }, hits);
                var hitButtons = new List<int>();
                foreach (var hit in hits) {
                    var owner = hit.gameObject.GetComponentInParent<UIButton>();
                    hitButtons.Add(owner == null ? 0 : owner.GetInstanceID());
                }
                rows.Add(new { button = button.GetInstanceID(), room_blocked = room._isBlocked,
                    clicks_locked = room._areClicksLocked, buttons_enabled = UIButton.AreButtonsEnabled,
                    button_active = button.IsActive, raycast_target = graphic.raycastTarget,
                    event_topmost = Topmost(button, graphic), room_hits = hitButtons,
                    native_hit = button.IsMousePosInSpriteArea(new Vector3(point.x, point.y, 0), room._camera) });
            }
        }
        return rows;
    }

    static List<T> Active<T>() where T : Component {
        var result = new List<T>();
        foreach (var item in Resources.FindObjectsOfTypeAll<T>()) if (Visibility.Active(item)) result.Add(item);
        return result;
    }
    static string Key(Component component, string kind) => kind + ":" + component.GetInstanceID();
    static bool GroupInteractive(CanvasGroup? group) => group != null && group.gameObject.activeInHierarchy &&
        group.alpha >= .99f && group.interactable && group.blocksRaycasts;

    public ViewState Read() {
        var state = ReadOriginal();
        var peephole = state.ActiveActionable?.TryCast<PeepholeTrigger>();
        state = state with { Description = VisitorTransitions.Project(state.Description,
            peephole?._room?.Pointer.ToInt64(), peephole?.IsLooking == true) };
        CharacterAudit.Refresh(people, Presentation.InHouse);
        return agentBindings.Describe(state, Presentation, people);
    }
    ViewState ReadOriginal() {
        bool localizationReady = startupLocalization.Tick();
        RenderedTexts.Clear();
        Presentation.Refresh();
        newGameUsed |= Active<MainMenuView>().Any(menu => menu._isAlreadyStarted);
        var (calendar, time) = PlayerTimeViews.Read();
        if (Presentation.Special) { calendar = null; time = PlayerTimeReading.Unsettled(time); }
        var texts = new List<TextBlock>();
        var options = new List<TargetDescriptor>();
        var targets = new List<TargetDescriptor>();
        var bindings = new Dictionary<string, ViewBinding>();
        var seenTexts = new HashSet<string>();
        void AddText(TMP_Text? text, string kind) {
            var block = Visibility.Text(text, kind);
            if (block != null && kind == "label" && !AccessPolicy.StructuredText(block.text)) return;
            if (block != null && seenTexts.Add(block.kind + ":" + block.text)) { texts.Add(block); RenderedTexts.Add(block); }
        }
        var energy = PlayerStateReading.Energy(0, 0, 0);
        foreach (var hud in Active<HUDView>()) {
            if (Presentation.Special) continue;
            int slots = 0, capacity = 0, filled = 0;
            if (hud._actions?._actions != null) foreach (var action in hud._actions._actions) {
                if (!Visibility.Active(action)) continue;
                slots++;
                var fill = action._fill;
                bool borderVisible = action.GetComponentsInChildren<Graphic>(false).Any(graphic =>
                    Visibility.Visible(graphic) && (fill == null || !graphic.transform.IsChildOf(fill.transform)));
                if (!borderVisible) continue;
                capacity++;
                if (fill != null && fill.GetComponentsInChildren<Graphic>(false).Any(Visibility.Visible)) filled++;
            }
            energy = PlayerStateReading.Energy(slots, capacity, filled);
            if (energy.status == "visible") texts.Add(new TextBlock("label", "可见精力：" + filled + " / " + capacity, true));
            if (hud._itemHintView != null) foreach (var text in hud._itemHintView.GetComponentsInChildren<TMP_Text>(false))
                AddText(text, "label");
        }
        string epoch = Presentation.Epoch + ":" + DialogueGeneration;
        var popups = Active<PopupWindow>().Where(popup => Visibility.Visible(popup._bg) &&
            popup._popupButtons.Any(button => Visibility.Visible(button._button.targetGraphic) && Topmost(button._button, button._button.targetGraphic))).ToList();
        if (popups.Count > 1) throw new InvalidOperationException("AMBIGUOUS_TOPMOST_POPUP");
        if (popups.Count == 1) {
            var popup = popups[0]; texts.Clear(); AddText(popup._title, "dialogue");
            foreach (var button in popup._popupButtons) {
                var label = Visibility.Text(button._text, "label");
                if (label == null) continue;
                if (AccessPolicy.RestrictedPopup(Visibility.Text(popup._title, "dialogue")?.text ?? "") &&
                    !new[] { "否", "取消", "返回", "No", "Cancel" }.Contains(label.text)) continue;
                bool Available() => Visibility.Visible(popup._bg) && button._button.IsInteractable() &&
                    Visibility.Visible(button._button.targetGraphic) && Topmost(button._button, button._button.targetGraphic);
                string key = Key(button, "popup");
                options.Add(new TargetDescriptor(key, label.text, Available(), Visibility.Bounds(button._text)));
                bindings[key] = new ViewBinding(key, Available,
                    () => button._button.OnSubmit(new BaseEventData(EventSystem.current)), "option", UiButton: button._button);
            }
            return new ViewState(new StateDescription(epoch, options.Any(item => item.Enabled) ? "choice" : "transition",
                texts, options, new(), false, false, new(), new NativeFlow(epoch),
                PlayerStateReading.Build(null, energy, CloseUps.UnseenInventory(), texts, time)), bindings, null, popup._inputHandler, null);
        }
        foreach (var pause in Active<PauseMenuView>().Where(item => item.IsPaused && Visibility.Active(item._pauseContent.transform))) {
            bool available = !pause.IsChanging && Visibility.Visible(pause._continueButton.targetGraphic) &&
                Topmost(pause._continueButton, pause._continueButton.targetGraphic);
            texts.Clear();
            foreach (var text in pause._continueButton.GetComponentsInChildren<TMP_Text>(false)) AddText(text, "label");
            return new ViewState(new StateDescription(epoch, "menu", texts, new(), new(), false, available, new(),
                new NativeFlow(epoch), PlayerStateReading.Build(null, energy, CloseUps.UnseenInventory(), texts, time)),
                new(), null, Presentation.Input, null, BackAction: () => {
                    if (!pause.IsPaused || pause.IsChanging || !Topmost(pause._continueButton, pause._continueButton.targetGraphic))
                        throw new InvalidOperationException("PAUSE_RESUME_UNAVAILABLE");
                    pause._continueButton.OnSubmit(new BaseEventData(EventSystem.current));
                });
        }
        var movies = Active<EndingView>().Where(movie => movie._isShowing).ToList();
        if (movies.Count > 1) throw new InvalidOperationException("AMBIGUOUS_MOVIE_VIEW");
        if (movies.Count == 1) {
            var movie = movies[0];
            bool intro = Active<MainMenuView>().Any(menu => menu._isAlreadyStarted &&
                menu._gachaWindow != null && menu._gachaWindow._cartoonWatcher == movie);
            AddText(movie._subtitlesText, "subtitle");
            return new ViewState(new StateDescription(epoch, "transition", texts, options, targets, false, false,
                new(), new NativeFlow(epoch, intro && !movie._isSkipping, stage: "movie", progress: Presentation.FinitePlayback()),
                PlayerStateReading.Build(null, energy, CloseUps.UnseenInventory(), texts, time)), bindings, null, movie._inputHandler, null,
                intro ? movie : null);
        }
        FakeDialogRunner? runner = null;
        bool inspecting = false;
        bool awaitingInspection = false;
        bool awaitingDialogue = false;
        foreach (var candidate in Active<FakeDialogRunner>()) {
            int before = texts.Count;
            int optionsBefore = options.Count;
            bool candidateInspection = false;
            if (candidate._isSubtitleShown && candidate._subtitlesView != null)
                AddText(candidate._subtitlesView._text, "dialogue");
            AddText(candidate._usualLineViewText, "dialogue");
            if (candidate.lineView != null) AddText(candidate.lineView.lineText, "dialogue");
            AddText(candidate._optionsLineViewText, "dialogue");
            var list = candidate.optionsView;
            if (list != null && Visibility.Active(list)) {
                AddText(list.lastLineText, "dialogue");
                if (list.optionViews != null) for (int i = 0; i < list.optionViews.Count; i++) {
                    var view = list.optionViews[i];
                    if (view == null || !Visibility.Active(view)) continue;
                    var fake = view.TryCast<FakeOptionView>();
                    TMP_Text display = fake != null ? fake._text : view.text;
                    var block = Visibility.Text(display, "label");
                    if (block == null) continue;
                    string key = Key(view, "option");
                    bool Available() {
                        var option = fake != null ? fake.Option : view.Option;
                        return Visibility.Visible(display) && GroupInteractive(list.canvasGroup) &&
                            view.IsActive() && view.IsInteractable() && option != null && option.IsAvailable &&
                            !view.hasSubmittedOptionSelection;
                    }
                    options.Add(new TargetDescriptor(key, block.text, Available(), Visibility.Bounds(display)));
                    bindings[key] = new ViewBinding(key, Available, () => {
                        var events = EventSystem.current ?? throw new InvalidOperationException("EVENT_SYSTEM_MISSING");
                        view.OnSubmit(new BaseEventData(events));
                    }, "option", view);
                }
            }
            var signs = candidate._dialogSignsView;
            if (signs != null && signs.AllContainers != null) {
                foreach (var container in signs.AllContainers) {
                    if (container != null && InspectionSampling.Visible(container.Content, container)) candidateInspection = true;
                }
            }
            inspecting |= candidateInspection;
            // Photo content starts off screen while its original moving container is already active.
            bool awaiting = !candidateInspection && texts.Count == before && options.Count == optionsBefore &&
                candidate.lineView?.currentLine != null && signs?.AllContainers != null &&
                signs.AllContainers.Any(container => Visibility.Active(container) &&
                    container.TryCast<DialogSignElementViewMovingContent>() != null);
            awaitingInspection |= awaiting;
            // An active dialogue panel can be blank between lines; it is not an available lookout.
            bool emptyDialogue = DecisionReadiness.AwaitingDialogue(
                Active<DialogView>().Any(view => view._isActive && view._fakeDialogRunner == candidate),
                texts.Count > before, options.Count > optionsBefore, candidateInspection);
            awaitingDialogue |= emptyDialogue;
            if (texts.Count > before || options.Count > optionsBefore || candidateInspection || awaiting || emptyDialogue) {
                if (runner != null && runner != candidate) throw new InvalidOperationException("AMBIGUOUS_DIALOGUE_VIEW");
                runner = candidate;
            }
        }
        foreach (var subtitles in Active<SubtitlesView>()) {
            if (runner?._isSubtitleShown == true && runner._subtitlesView == subtitles) continue;
            AddText(subtitles._text, "subtitle");
        }
        bool dialogue = runner != null;
        string? personId = null;
        if (runner != null) {
            var dialogViews = Active<DialogView>().Where(view => view._isActive && view._fakeDialogRunner == runner &&
                view._currentCharacter != null).ToList();
            if (dialogViews.Count > 1) throw new InvalidOperationException("AMBIGUOUS_DIALOGUE_PERSON");
            if (dialogViews.Count == 1) personId = PersonIdentity.Observe(people, dialogViews[0]._currentCharacter);
            if (personId != null) for (int i = 0; i < options.Count; i++) options[i] = options[i] with { PersonId = personId };
        }
        if (!dialogue && calendar == null) {
            var zooms = Active<ZoomInteractable>().Where(item => item._isOpened && Presentation.Contains(item)).ToList();
            if (zooms.Count > 1) throw new InvalidOperationException("AMBIGUOUS_DOCUMENT_VIEW");
            if (zooms.Count == 1) return new ViewState(new StateDescription(epoch, "inspection", texts, new(), new(),
                false, true, new(), new NativeFlow(epoch), PlayerStateReading.Build(null, energy, CloseUps.UnseenInventory(), texts, time)),
                new(), null, zooms[0]._inputHandler, null, BackAction: zooms[0].Close);
        }
        if (calendar?._holidayName != null)
            AddText(calendar._holidayName.GetComponent<TMP_Text>(), "label");
        var closeUp = CloseUpViews.Current(Presentation.Special ? Presentation.Contains : null);
        if (closeUp == null) CloseUps.LeavePresentation();
        bool canContinue = DialogueAdvance.CanContinue(runner?.lineView?.currentLine != null,
            runner != null && (Visibility.Visible(runner._usualLineViewText) || Visibility.Visible(runner.lineView?.lineText) ||
                runner._isSubtitleShown && runner._subtitlesView != null && Visibility.Visible(runner._subtitlesView._text)),
            inspecting, options.Count);
        bool roomOpen = false, roomBlocked = false;
        if (Presentation.InHouse && calendar == null && !dialogue && closeUp == null) foreach (var room in Active<RoomDisplayer>().Where(Presentation.Contains)) {
            if (!room._isOpened) continue;
            roomOpen = true;
            roomBlocked |= room._isBlocked || room._areClicksLocked;
            foreach (var entry in RoomEntryCatalog.Local(room,SemanticPlaces.Manager()!)) {
                var button = entry.Button;
                var image = button._image;
                var person = entry.Person;
                bool Available() => entry.Available();
                string key = Key(button, "room");
                var visibleLabel = button.GetComponentInChildren<TMP_Text>();
                string label = Visibility.Text(visibleLabel, "label")?.text ?? RoomObjectLabel(button);
                string? targetPerson = PersonIdentity.Observe(people, person?.Data);
                if (targetPerson != null) label = label == "当前可见人物" ? "与角色" + targetPerson[10..] + "互动" : label + "（角色" + targetPerson[10..] + "）";
                targets.Add(new TargetDescriptor(key, label, Available(), Visibility.Bounds(image), targetPerson));
                bool narrative = Active<NarrativeRoomObject>().Any(item => item._uiButton == button);
                bindings[key] = new ViewBinding(key, Available, button.Click, narrative ? "room_narrative" : "room_hotspot", RoomButton: button);
            }
        }
        InputHandling? input = Presentation.Input;
        bool canBack = calendar != null || inspecting && canContinue || !dialogue && roomOpen && !roomBlocked ||
            !dialogue && closeUp != null && CloseUpViews.CanLeave(closeUp);
        AActionableObjectView? activeActionable = null;
        foreach (var actionable in Active<AActionableObjectView>().Where(item => Presentation.InHouse && Presentation.Contains(item))) {
            if (!actionable.IsLooking) continue;
            if (activeActionable != null && activeActionable != actionable) throw new InvalidOperationException("AMBIGUOUS_ACTIVE_VIEW");
            activeActionable = actionable;
            if (!dialogue && closeUp == null && !roomBlocked && actionable.CanLeave && !actionable._isAnimating) canBack = true;
        }
        bool worldBusy = Active<TheHoleInteractable>().Any(item => Presentation.Contains(item) && item._isInteracting);
        // Original construction animations can leave the action map enabled while the player is immobilized.
        var worldPlayers = Active<PlayerController>().Where(player => Presentation.Contains(player) && player._inputHandler == input).ToList();
        bool world = !worldBusy && calendar == null && !dialogue && closeUp == null && !roomOpen && activeActionable == null && input != null &&
            input._inUiCounter == 0 && input._playerInputActions.m_World_Move.enabled && input._playerInputActions.m_World_Look.enabled && worldPlayers.Count == 1;
        if (world) {
            // Direct semantic entries own their object. The original world-input path below
            // only remains for types this adapter does not expose directly.
            SemanticInteractions.Add(Presentation, input, targets, bindings, people);
            SemanticTriggers.Add(Presentation, input, targets, bindings);
            foreach (var source in Active<RaycastSource>().Where(Presentation.Contains)) {
                var hints = Active<OpenRoomView>().Where(hint => hint._isShowing && Visibility.Visible(hint._subjectText)).ToList();
                if (hints.Count != 1) continue;
                var hint = hints[0];
                string label = (Visibility.Text(hint._subjectText, "label")?.text ?? "") + "：" +
                    (Visibility.Text(hint._actionText, "label")?.text ?? "");
                if (!AccessPolicy.StructuredText(label)) continue;
                bool VisibleHover(ARaycastTarget target) => source._currentTarget == target && target.IsTargeted &&
                    hint._isShowing && Visibility.Visible(hint._subjectText) && hint._currentTarget != null &&
                    hint._currentTarget.gameObject == target.gameObject;
                var currentTarget = source.Target;
                if (currentTarget == null && source._currentTarget != null && VisibleHover(source._currentTarget))
                    currentTarget = source._currentTarget;
                if (currentTarget == null) continue;
                var owners = Active<AInteractableObject>().Where(item => Presentation.Contains(item) && item._raycastTarget == currentTarget).ToList();
                // A supported direct interaction owns this target, including when the original
                // conditions are currently false. Do not also publish the world-input entry.
                if (owners.Any(item => SemanticInteractions.Handles(item, Presentation, input))) continue;
                // Original actionable controllers may reference a raycast object in a sibling hierarchy.
                var actionables = Active<AActionableObjectView>().Where(item => Presentation.Contains(item) && item._raycastTarget == currentTarget).ToList();
                if (actionables.Count > 1) throw new InvalidOperationException("AMBIGUOUS_ACTIONABLE_TARGET");
                var actionable = actionables.SingleOrDefault();
                if (actionable != null && bindings.ContainsKey("view:" + actionable.GetInstanceID())) continue;
                if (owners.Any(item => !AccessPolicy.Component(item.GetIl2CppType().Name))) continue;
                bool Available() => (source.Target == currentTarget || VisibleHover(currentTarget)) &&
                    Visibility.Active(currentTarget) && !currentTarget.IsLocked &&
                    (owners.Count > 0
                        ? owners.Any(item => AccessPolicy.Component(item.GetIl2CppType().Name) && item._isEnabled && item._lockCount == 0 && item.HardConditions && item.SoftConditions)
                        : actionable != null && !actionable._isLocked && !actionable._isAnimating && actionable.CanShowHint);
                string key = Key(currentTarget, "world");
                targets.Add(new TargetDescriptor(key, label, Available()));
                bindings[key] = new ViewBinding(key, Available, null, "world_input");
            }
        }
        var inventory = CloseUps.UnseenInventory(dialogue &&
            closeUp?.TryCast<_Code.Infrastructure.CloseUps.Views.FridgeCloseUpView>() != null ? "not_observed" : "not_visible");
        if (!dialogue && closeUp != null) CloseUps.Read(closeUp, targets, bindings, AddText, texts, inventory);
        bool terminalMenu = false;
        if (calendar == null && !dialogue && closeUp == null && !world && !roomOpen) {
            foreach (var button in Active<Button>()) {
                var graphic = button.targetGraphic;
                if (!Visibility.Visible(graphic)) continue;
                var label = Visibility.Text(button.GetComponentInChildren<TMP_Text>(), "label");
                if (label?.text == "新游戏" && gameBecamePlayable && Topmost(button, graphic!)) terminalMenu = true;
                if (label?.text != "新游戏" || newGameUsed) continue;
                bool Available() => localizationReady && Visibility.Visible(graphic) && button.IsActive() && button.IsInteractable() && Topmost(button, graphic!);
                string key = Key(button, "ui");
                targets.Add(new TargetDescriptor(key, label?.text ?? "当前可见按钮", Available(), Visibility.Bounds(graphic!)));
                bindings[key] = new ViewBinding(key, Available, () => {
                    var events = EventSystem.current ?? throw new InvalidOperationException("EVENT_SYSTEM_MISSING");
                    button.OnSubmit(new BaseEventData(events));
                }, "ui_button");
            }
        }
        string phase = calendar != null || inspecting ? "inspection" : awaitingInspection || awaitingDialogue ? "transition" : options.Count > 0 ? "choice" : dialogue ? "dialogue" :
            closeUp != null ? closeUp._isChangingState || CloseUps.Inspecting || CloseUps.Busy(closeUp) ? "transition" : "menu" :
            world ? "world" : roomBlocked ? "transition" : roomOpen ? "menu" : targets.Any(t => t.Enabled) ? "menu" :
            terminalMenu ? "menu" : DecisionReadiness.ActionablePhase(activeActionable != null,
                activeActionable?._isAnimating == true, activeActionable?.CanLeave == true);
        gameBecamePlayable |= phase == "world";
        var places = Presentation.InHouse && (world || phase == "menu" && roomOpen && canBack)
            ? SemanticPlaces.Read(bindings) : new List<TargetDescriptor>();
        string? place = Presentation.LocationLabel ?? (Presentation.InHouse ? SemanticPlaces.Current(activeActionable) : null);
        string worldPlace = Presentation.InHouse ? "走廊" : "当前场景";
        if (place != null || world) texts.Insert(0, new TextBlock("label", "地点：" + (place ?? worldPlace), true));
        if (world) {
            texts.Add(new TextBlock("label", "当前姿态：" + (worldPlayers[0]._character.IsCrouched() ? "蹲下" : "站立"), true));
        }
        bool observationView = activeActionable?.TryCast<PeepholeTrigger>() != null ||
            activeActionable?.TryCast<WindowBlindsTrigger>() != null || activeActionable?.TryCast<WindowCurtainsTrigger>() != null;
        bool autoReturn = calendar == null && phase == "inspection" && !inspecting && !observationView && canBack && options.Count == 0 && targets.Count == 0;
        return new ViewState(new StateDescription(epoch, phase, texts, options, targets, canContinue, canBack, places,
            new NativeFlow(epoch + (closeUp?.TryCast<_Code.Infrastructure.CloseUps.Views.Radio.RadioCloseUpView>() != null
                    ? ":radio-line:" + CloseUps.RadioLineGeneration : ""),
                can_auto_return: autoReturn, stage: terminalMenu ? "terminal_menu" : Presentation.Credits ? "credits" : Presentation.Special ? "special_scene" : null,
                progress: AutomaticProgress ?? CloseUps.Progress ?? Presentation.FinitePlayback(), can_auto_tune_radio: CloseUps.CanAutoTune(closeUp),
                can_play_sequence: false),
            PlayerStateReading.Build(place ?? (world ? worldPlace : null), energy, inventory, texts, time), personId,
            inspecting ? InspectionSubjects.Read(runner?._dialogSignsView, people) : null),
            bindings, runner, closeUp?.InputHandler ?? input, activeActionable, CloseUp: closeUp, Calendar: calendar);
    }

    static bool Topmost(Component owner, Graphic image) {
        var events = EventSystem.current;
        if (events == null) return false;
        var rect = Visibility.Clip(image);
        var data = new PointerEventData(events) { position = rect.center };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        events.RaycastAll(data, hits);
        if (hits.Count == 0) return false;
        var go = hits[0].gameObject;
        return go == owner.gameObject || go.transform.IsChildOf(owner.transform);
    }
    static string RoomObjectLabel(UIButton button) {
        var person = Active<CharacterRoomObjectView>().SingleOrDefault(view =>
            view.GetComponentsInChildren<UIButton>(false).Any(item => item == button));
        return person != null ? "当前可见人物" : InteractionLabels.RoomObject(button);
    }
}

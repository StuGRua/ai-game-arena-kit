using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using _Code.Infrastructure.CloseUps.Views.Radio;

namespace Ninah.Native;

internal sealed class RadioTuner {
    readonly RadioCloseUpView radio;
    readonly Func<long> line;
    readonly List<(int Band, float Position)> samples = new();
    int sample, stage, waitUntil;
    string? first, second;
    long firstLine;
    int bestBand;
    float bestPosition, bestScore = -1;
    int refinement;
    public bool Complete { get; private set; }
    public RadioCloseUpView Owner => radio;
    public float VisibleStability => bestScore;
    public RadioTuner(RadioCloseUpView radio, Func<long> line) {
        if (!Ready(radio)) throw new InvalidOperationException("RADIO_NOT_READY");
        this.radio = radio; this.line = line;
        for (int band = 0; band < 2; band++) for (int position = 0; position <= 20; position++)
            samples.Add((band, position / 20f));
    }
    public static bool Ready(RadioCloseUpView view) => Visibility.Active(view) && view.IsEntered &&
        !view._isChangingState && Visibility.Visible(view._radioKnobController._image);
    void Position(float value) {
        var knob = radio._radioKnobController;
        if (!Visibility.Visible(knob._image) || !knob._isActive || knob.sensitivity == 0)
            throw new InvalidOperationException("RADIO_KNOB_UNAVAILABLE");
        float angle = knob.maxAngle + value * (knob.minAngle - knob.maxAngle);
        float current = knob.maxAngle + knob.Value * (knob.minAngle - knob.maxAngle);
        knob.RotateKnob((angle - current) / knob.sensitivity);
    }
    public void Tick() {
        if (Complete || Time.frameCount < waitUntil) return;
        if (!Ready(radio)) { Release(); Complete = true; return; }
        if (radio._isTutorActive) { radio.LeaveTutor(); waitUntil = Time.frameCount + 2; return; }
        if (sample == samples.Count) {
            if (refinement < 3 && bestScore >= 0) {
                float spacing = .005f * Mathf.Pow(.1f, refinement++);
                float center = bestPosition;
                for (int step = -10; step <= 10; step++) samples.Add((bestBand, Mathf.Clamp01(center + step * spacing)));
            } else {
                if (bestScore < 0) throw new InvalidOperationException("RADIO_NO_COMPARABLE_VISIBLE_SIGNAL");
                SelectBand(bestBand); Position(bestPosition); Release(); Complete = true; return;
            }
        }
        var point = samples[sample];
        if (stage == 0) {
            Release(); SelectBand(point.Band);
            radio._radioKnobController.OnPointerDown(new PointerEventData(EventSystem.current));
            Position(Mathf.Clamp01(point.Position - .00001f));
            stage = 1; waitUntil = Time.frameCount + 2;
        } else if (stage == 1) {
            first = Visibility.Text(radio._messageBox, "subtitle")?.text; firstLine = line();
            Position(Mathf.Clamp01(point.Position + .00001f));
            stage = 2; waitUntil = Time.frameCount + 2;
        } else if (stage == 2) {
            second = Visibility.Text(radio._messageBox, "subtitle")?.text;
            Position(point.Position); stage = 3; waitUntil = Time.frameCount + 2;
        } else {
            string? third = Visibility.Text(radio._messageBox, "subtitle")?.text;
            float score = firstLine == line() ? RadioSignal.Stability(first, second, third) : -1;
            if (score > bestScore) { bestScore = score; bestPosition = point.Position; bestBand = point.Band; }
            if (score == 1) { Position(point.Position); Release(); Complete = true; return; }
            sample++; stage = 0;
        }
    }
    void SelectBand(int band) => (band == 0 ? radio._radioButtonsController._amButton : radio._radioButtonsController._fmButton)
        .OnPointerDown(new PointerEventData(EventSystem.current));
    public void Release() => radio._radioKnobController.OnPointerUp(new PointerEventData(EventSystem.current));
}

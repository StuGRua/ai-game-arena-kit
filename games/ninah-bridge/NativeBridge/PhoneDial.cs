using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using _Code.Infrastructure.CloseUps.Views.Phone;

namespace Ninah.Native;

internal sealed class PhoneDial {
    readonly PhoneCloseUpView phone;
    readonly string number;
    int digit = -1;
    PhoneButtonView? pressed;
    double nextAt;
    bool callSent;
    public bool Complete { get; private set; }
    public PhoneCloseUpView Owner => phone;
    public bool CallSubmitted => callSent;
    public PhoneDial(PhoneCloseUpView phone, string number) {
        if (number.Length != 6 || number.Any(value => value < '0' || value > '9'))
            throw new InvalidOperationException("INVALID_PHONE_NUMBER");
        this.phone = phone; this.number = number;
        if (!Ready(phone)) throw new InvalidOperationException("PHONE_NOT_READY");
    }
    public static bool Ready(PhoneCloseUpView phone) => Visibility.Active(phone) && phone.IsEntered &&
        !phone._isChangingState && !phone.IsAnimating && phone._phoneState == EPhoneState.EnteringNumber;
    string ScreenDigits() => new((Visibility.Text(phone._screenText, "label")?.text ?? "")
        .Where(value => value >= '0' && value <= '9').ToArray());
    public void Tick(double now) {
        if (Complete || now < nextAt) return;
        if (pressed != null) {
            pressed.OnPointerUp(new PointerEventData(EventSystem.current)); pressed = null;
            nextAt = now + .08; return;
        }
        if (callSent) {
            if (!Visibility.Active(phone) || !phone.IsEntered || phone._phoneState != EPhoneState.EnteringNumber || phone.IsAnimating) Complete = true;
            return;
        }
        if (!Ready(phone)) throw new InvalidOperationException("PHONE_CHANGED_DURING_DIAL");
        if (digit >= 0 && ScreenDigits() != number.Substring(0, digit))
            throw new InvalidOperationException("PHONE_DIGIT_READBACK_MISMATCH");
        EPhoneKey key = digit < 0 ? EPhoneKey.Clear : digit < number.Length ? (EPhoneKey)(number[digit] - '0') : EPhoneKey.Call;
        var buttons = phone._phoneButtonViews.Where(button => Visibility.Active(button) && button._phoneKey == key &&
            button.GetComponentsInChildren<Graphic>(false).Any(Visibility.Visible)).ToList();
        if (buttons.Count != 1) throw new InvalidOperationException("PHONE_KEY_UNAVAILABLE");
        pressed = buttons[0];
        pressed.OnPointerDown(new PointerEventData(EventSystem.current));
        callSent = key == EPhoneKey.Call;
        digit++; nextAt = now + .08;
    }
    public void Release() {
        if (pressed == null) return;
        pressed.OnPointerUp(new PointerEventData(EventSystem.current)); pressed = null;
    }
}

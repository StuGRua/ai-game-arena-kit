using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using _Code.Infrastructure.DayNight;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;

namespace Ninah.Native;

internal static class PlayerTimeViews {
    public static (CalendarInteractable? Opened, List<PlayerStateItem> Items) Read() {
        var calendars = Resources.FindObjectsOfTypeAll<CalendarInteractable>()
            .Where(view => view != null && view.gameObject.scene.IsValid() && view.gameObject.scene.isLoaded).ToList();
        var controllers = calendars.Where(view => view._dayNightController != null)
            .Select(view => view._dayNightController).GroupBy(controller => controller.Pointer).Select(group => group.First()).ToList();
        if (controllers.Count > 1) throw new InvalidOperationException("AMBIGUOUS_DAY_NIGHT_CONTROLLER");
        IDayNightController? controller = controllers.SingleOrDefault();
        var result = new List<PlayerStateItem> {
            PlayerTimeReading.Period(controller == null ? null : (int)controller.CurrentTimeOfDay),
            PlayerTimeReading.Day(controller?.Day) };
        var opened = calendars.Where(view => Visibility.Active(view) && view._isOpened).ToList();
        if (opened.Count > 1) throw new InvalidOperationException("AMBIGUOUS_CALENDAR_VIEW");
        var current = opened.SingleOrDefault();
        string key = current == null ? "calendar" : "calendar:" + current.GetInstanceID();
        if (current == null) {
            result.Add(PlayerTimeReading.Calendar(false, null, null, 0, 0, key));
            return (null, result);
        }
        var paper = current._holidayPaperSheet;
        if (current._camera == null || !current._camera.activeInHierarchy || paper == null ||
            !Visibility.Active(paper) || !paper.enabled || !paper.isVisible) {
            result.Add(PlayerTimeReading.Calendar(true, null, null, 0, 0, key));
            return (current, result);
        }
        var material = paper.sharedMaterial;
        // The verified URP/Lit calendar renders _BaseMap; _MainTex is a legacy property.
        var texture = material != null && material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : null;
        var sprites = current._calendarDays == null || texture == null ? new List<Sprite>() :
            current._calendarDays.Where(page => page?.HolidayPaperSheetMaterial != null &&
                page.HolidayPaperSheetMaterial.texture == texture).Select(page => page.HolidayPaperSheetMaterial).ToList();
        var sprite = sprites.Count == 1 ? sprites[0] : null;
        result.Add(PlayerTimeReading.Calendar(true, sprite?.name, texture?.name,
            texture?.width ?? 0, texture?.height ?? 0, key));
        return (current, result);
    }
}

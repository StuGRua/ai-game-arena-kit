using System;
using System.Linq;
using UnityEngine;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

namespace Ninah.Native;

internal static class InteractionLabels {
    public static string RoomObject(UIButton button) {
        var narrative = Resources.FindObjectsOfTypeAll<NarrativeRoomObject>().SingleOrDefault(item => item._uiButton == button);
        if (narrative != null) return narrative._objectType switch {
            ENarrativeObject.Bedroom_Curtain => "窗帘",
            ENarrativeObject.Bedroom_Nightstand => "床头柜",
            ENarrativeObject.Bathroom_Window => "内窗",
            ENarrativeObject.BigRoom_Cross => "十字架",
            ENarrativeObject.BigRoom_Toy => "玩具",
            ENarrativeObject.Kitchen_Cupboards => "橱柜",
            ENarrativeObject.Office_Pictures => "照片",
            ENarrativeObject.Office_Magazine => "杂志",
            ENarrativeObject.Pantry_Box => "盒子",
            _ => throw new InvalidOperationException("OBJECT_LABEL_UNBOUND")
        };
        foreach (var room in Resources.FindObjectsOfTypeAll<BedroomView>()) {
            if (room._bed?._button == button) return "床铺";
            if (room._tvUiButton == button) return "电视";
            if (room._clock == button) return "时钟";
            if (room._babyCurtainButton == button) return "窗帘";
        }
        foreach (var room in Resources.FindObjectsOfTypeAll<KitchenView>()) if (room._fridgeButton == button) return "冰箱";
        foreach (var room in Resources.FindObjectsOfTypeAll<BathroomView>()) if (room._sink == button) return "洗手台与镜子";
        foreach (var room in Resources.FindObjectsOfTypeAll<BigRoomView>()) if (room._appleButton == button) return "苹果";
        throw new InvalidOperationException("OBJECT_LABEL_UNBOUND");
    }
}

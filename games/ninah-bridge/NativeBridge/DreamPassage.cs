using System;
using System.Linq;
using UnityEngine;
using _Code.Player;

namespace Ninah.Native;

internal sealed class DreamPassage {
    readonly int sceneHandle;
    readonly PlayerController player;
    readonly Vector2[] route = { new(-15.3f, 9.8f), new(-8.25f, 9.8f) };
    int waypoint;
    public bool Complete { get; private set; }
    public string Progress => "corridor-sequence:" + waypoint + ":" +
        (player == null ? "returned" : Math.Floor(player.transform.position.x * 5) + ":" + Math.Floor(player.transform.position.z * 5));
    public static bool Available(Presentation presentation) => presentation.Settled && presentation.Special &&
        presentation.Scene.buildIndex == 4 && presentation.Input != null && presentation.Input._inUiCounter == 0 &&
        presentation.Input._playerInputActions.m_World_Move.enabled && presentation.Input._playerInputActions.m_World_Look.enabled;
    public DreamPassage(Presentation presentation) {
        if (!Available(presentation)) throw new InvalidOperationException("AUTOMATIC_SEQUENCE_UNAVAILABLE");
        sceneHandle = (int)presentation.Scene.handle;
        player = Resources.FindObjectsOfTypeAll<PlayerController>().Single(item => presentation.Contains(item) && item._inputHandler == presentation.Input);
        var position = player.transform.position;
        if (position.x < -17 || position.x > -7 || position.z < 8 || position.z > 17 || position.y < -6 || position.y > -3)
            throw new InvalidOperationException("CORRIDOR_SEQUENCE_POSITION_UNVERIFIED");
        if (position.z < 10.1f) waypoint = 1;
    }
    public void Tick(Presentation presentation, string phase, NativeInput input) {
        if (Complete) return;
        if ((int)presentation.Scene.handle != sceneHandle || !presentation.Special) {
            input.Release();
            if (!presentation.Settled || presentation.Special || presentation.Scene.buildIndex != 1) return;
            Complete = true; return;
        }
        if (phase is "choice" or "dialogue" or "inspection" or "menu") { input.Release(); Complete = true; return; }
        if (!Available(presentation)) { input.Release(); return; }
        if (input.Active) return;
        var current = player.transform.position;
        var displacement = route[waypoint] - new Vector2(current.x, current.z);
        if (displacement.magnitude < .2f && waypoint == 0) { waypoint++; return; }
        if (displacement.magnitude < .08f) return;
        var direction = new Vector3(displacement.x, 0, displacement.y).normalized;
        var forward = presentation.Camera!.transform.forward; forward.y = 0; forward.Normalize();
        var right = new Vector3(forward.z, 0, -forward.x);
        float turn = Vector3.SignedAngle(forward, direction, Vector3.up);
        if (Math.Abs(turn) > 8) {
            input.Begin(presentation.Input!, Vector2.zero, new Vector2(Math.Sign(turn) * .35f, 0), 0, 50);
        } else {
            var move = new Vector2(Vector3.Dot(direction, right), Vector3.Dot(direction, forward));
            input.Begin(presentation.Input!, move.normalized, Vector2.zero, 0, displacement.magnitude < .4f ? 50 : 150);
        }
    }
}

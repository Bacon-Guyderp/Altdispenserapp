using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Room culling. Put this on a GameObject with one or more trigger colliders covering a room or area.
/// While the local player is inside, "Show While Inside" objects are on and "Hide While Inside" objects
/// are off. Outside, it's the other way round. Typical use: an interior that is only drawn when you're
/// in it, or an outdoor landscape that is hidden while you're in a closed building.
///
/// Put the zone's colliders on a layer that collides with the player, such as Default or Walkthrough,
/// and tick Is Trigger.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FPSBoosterZone : UdonSharpBehaviour
{
    public GameObject[] showWhileInside;
    public GameObject[] hideWhileInside;

    [Tooltip("Seconds to wait after leaving before swapping, so walking along a doorway doesn't flicker.")]
    public float exitDelay = 0.5f;

    int _inside;        // how many of this zone's trigger colliders the player is in

    void Start()
    {
        // Players usually spawn outside. If they spawn inside, OnPlayerTriggerEnter fires right away.
        Apply(false);
    }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        _inside++;
        if (_inside == 1) Apply(true);
    }

    public override void OnPlayerTriggerExit(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        _inside = Mathf.Max(0, _inside - 1);
        if (_inside > 0) return;
        SendCustomEventDelayedSeconds(nameof(_DelayedExit), exitDelay);
    }

    public void _DelayedExit()
    {
        // Every exit schedules a check. Only act if the player is still outside.
        if (_inside == 0) Apply(false);
    }

    void Apply(bool inside)
    {
        SetAll(showWhileInside, inside);
        SetAll(hideWhileInside, !inside);
    }

    void SetAll(GameObject[] list, bool on)
    {
        if (list == null) return;
        for (int i = 0; i < list.Length; i++) if (list[i] != null) list[i].SetActive(on);
    }
}

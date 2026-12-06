using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A safety tether anchored to the wall inside a cell whose SCP pulls people in (SCP-123, SCP-1960-J).
/// Press it to clip in: a line runs from the anchor to your harness, the SCP's pull can't drag you
/// (and SCP-123 can't rip things out of your hands), and you can't go further than the line's length.
/// Press it again, or walk out of the cell, to unclip. Local: only your own tether.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPTether : UdonSharpBehaviour
{
    public SCPPlayer player;
    public float length = 4.5f;

    public override void Interact()
    {
        if (player != null) player.ToggleTether(this);
    }
}

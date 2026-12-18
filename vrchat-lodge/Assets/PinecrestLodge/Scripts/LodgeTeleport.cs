using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>An elevator button or a door: press it to step to <see cref="destination"/>.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeTeleport : UdonSharpBehaviour
{
    public Transform destination;

    public override void Interact()
    {
        if (destination == null) return;
        Networking.LocalPlayer.TeleportTo(destination.position, destination.rotation);
    }
}

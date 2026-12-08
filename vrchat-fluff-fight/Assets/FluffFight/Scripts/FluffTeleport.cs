using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>An elevator button: takes you to <see cref="destination"/>. Anything you're holding (like Fluffy) comes too.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffTeleport : UdonSharpBehaviour
{
    public Transform destination;

    public override void Interact()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && destination != null) me.TeleportTo(destination.position, destination.rotation);
    }
}

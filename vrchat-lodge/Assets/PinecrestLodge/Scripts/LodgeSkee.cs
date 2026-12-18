using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>A scoring ring on the skee-ball lane. Balls you threw score for you; the ball
/// then rolls back to the rack.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeSkee : UdonSharpBehaviour
{
    public int points = 10;
    public LodgeTickets tickets;

    void OnTriggerEnter(Collider other)
    {
        if (other == null || !other.name.StartsWith("SkeeBall")) return;
        if (!Networking.IsOwner(other.gameObject)) return;
        if (tickets != null) tickets.Add(points);
        VRCObjectSync sync = other.GetComponent<VRCObjectSync>();
        if (sync != null) sync.Respawn();
    }
}

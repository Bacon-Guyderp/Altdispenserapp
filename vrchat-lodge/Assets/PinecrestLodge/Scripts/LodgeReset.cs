using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>Sends balls, pins and putters back where they started (bowling, mini golf, skee-ball).</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeReset : UdonSharpBehaviour
{
    public VRCObjectSync[] items;
    public UdonSharpBehaviour alsoNotify;
    public string alsoEvent;

    public override void Interact()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null) continue;
            Networking.SetOwner(me, items[i].gameObject);
            items[i].Respawn();
        }
        if (alsoNotify != null && !string.IsNullOrEmpty(alsoEvent)) alsoNotify.SendCustomEvent(alsoEvent);
    }
}

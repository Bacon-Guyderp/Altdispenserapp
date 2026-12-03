using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>One of the exits from SCP-106's pocket dimension. Walk into it: only one of them leads back.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPPocketExit : UdonSharpBehaviour
{
    public SCPPlayer player;
    public int index;

    public override void OnPlayerTriggerEnter(VRCPlayerApi p)
    {
        if (p == null || !p.isLocal || player == null) return;
        player.PocketExit(index);
    }

    public override void Interact()
    {
        if (player != null) player.PocketExit(index);
    }
}

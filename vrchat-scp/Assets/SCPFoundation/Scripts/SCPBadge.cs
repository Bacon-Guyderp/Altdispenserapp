using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// One slot in the roster of players who chose the SCP role (the hostile SCPs leave them alone). A player claims a
/// free slot by taking ownership of it. A slot counts only while its owner is the player it names, so a player who
/// leaves (the slot passes to someone else) drops off the roster by itself.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCPBadge : UdonSharpBehaviour
{
    public SCPFacility facility;
    [UdonSynced] public bool on;
    [UdonSynced] public int playerId = -1;
    private bool _mine;

    /// <summary>The player this slot marks as an SCP, or -1.</summary>
    public int Holder()
    {
        if (!on || playerId < 0) return -1;
        VRCPlayerApi o = Networking.GetOwner(gameObject);
        return o != null && o.playerId == playerId ? playerId : -1;
    }

    public void Claim()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(lp, gameObject);
        on = true;
        playerId = lp.playerId;
        _mine = true;
        RequestSerialization();
    }

    public void Release()
    {
        _mine = false;
        if (!Networking.IsOwner(gameObject)) return;
        on = false;
        playerId = -1;
        RequestSerialization();
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        // someone took our slot at the same moment: find another one
        if (_mine && player != null && !player.isLocal)
        {
            _mine = false;
            if (facility != null) SendCustomEventDelayedSeconds(nameof(_Reclaim), Random.Range(0.5f, 1.5f));
        }
    }

    public void _Reclaim()
    {
        if (facility != null && facility.player != null && facility.player.role == SCPPlayer.ROLE_SCP) facility.ClaimBadge();
    }
}

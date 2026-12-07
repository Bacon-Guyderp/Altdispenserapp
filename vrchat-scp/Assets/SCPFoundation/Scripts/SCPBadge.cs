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
    // the holder's last SCP ability, played out on everyone else's client (see SCPPlayer.ScpHit)
    [UdonSynced] public int fxSeq, fxKind, fxTarget = -1;
    [UdonSynced] public Vector3 fxPos;
    [UdonSynced] public float fxRadius;
    private bool _mine, _primed;
    private int _seen;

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

    /// <summary>Use an ability on one player (target >= 0) or on everyone within radius of pos (target -1).</summary>
    public void Strike(int kind, int target, Vector3 pos, float radius)
    {
        if (!Networking.IsOwner(gameObject)) return;
        fxKind = kind;
        fxTarget = target;
        fxPos = pos;
        fxRadius = radius;
        fxSeq++;
        _seen = fxSeq;
        RequestSerialization();
    }

    public override void OnDeserialization()
    {
        if (!_primed) { _primed = true; _seen = fxSeq; return; }    // whatever happened before we got here
        if (fxSeq == _seen) return;
        _seen = fxSeq;
        if (Holder() < 0 || facility == null || facility.player == null) return;
        facility.player.ScpHit(fxKind, fxTarget, fxPos, fxRadius, playerId);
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

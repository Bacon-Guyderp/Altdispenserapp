using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// One Fluffy's shared fight state: health, total hits, deaths and its biggest hit. Whoever
/// lands a hit takes ownership, writes the hit and serializes; everyone plays the effects when the
/// hit number changes. At 0 health that Fluffy DIES: its corpse lies there (still throwable) until a
/// fresh one respawns on its bed. Whoever landed the killing blow gets the credit.
/// FluffBoard reads every manager for the score board.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffManager : UdonSharpBehaviour
{
    public FluffyTarget fluffy;
    public float maxHealth = 250f;
    public float respawnSeconds = 20f;

    [UdonSynced] public float health = 250f;
    [UdonSynced] public bool dead;
    [UdonSynced] public int totalHits, deaths, hitSeq, respawnMs, diedMs;
    [UdonSynced] public string killer = "";
    [UdonSynced] public Vector3 lastPoint, lastDir;
    [UdonSynced] public float lastPower, lastDamage;
    [UdonSynced] public int lastKind;
    [UdonSynced] public float bestHit;
    [UdonSynced] public string bestName = "";

    // the local player's own stats against this Fluffy (not synced)
    public int myHits;
    public float myBest, myDamage;

    private int _seenSeq;
    private bool _seenDead;

    void Start()
    {
        if (Networking.IsOwner(gameObject)) health = maxHealth;
        _seenSeq = hitSeq;
        _seenDead = dead;
    }

    public void RegisterHit(Vector3 point, Vector3 dir, float power, float damage, int kind)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);

        totalHits++;
        hitSeq++;
        lastPoint = point;
        lastDir = dir;
        lastPower = power;
        lastKind = kind;
        if (dead) lastDamage = 0f;                 // a corpse: it still flies and bleeds, but no damage
        else
        {
            lastDamage = damage;
            health -= damage;
            if (health <= 0f)
            {
                health = 0f;
                dead = true;
                deaths++;
                killer = me.displayName;
                diedMs = Networking.GetServerTimeInMilliseconds();
                respawnMs = diedMs + (int)(respawnSeconds * 1000f);
            }
        }
        if (lastDamage > bestHit)
        {
            bestHit = lastDamage;
            bestName = me.displayName;
        }
        myHits++;
        myDamage += lastDamage;
        if (lastDamage > myBest) myBest = lastDamage;

        RequestSerialization();
        Apply();
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (fluffy == null) return;
        if (hitSeq != _seenSeq)
        {
            _seenSeq = hitSeq;
            fluffy.PlayHit(lastPoint, lastDir, lastPower, lastDamage, lastKind, hitSeq);
        }
        if (dead != _seenDead)
        {
            _seenDead = dead;
            fluffy.SetDead(dead, false);
        }
    }

    void Update()
    {
        if (!dead || !Networking.IsOwner(gameObject) || Networking.GetServerTimeInMilliseconds() - respawnMs < 0) return;
        if (fluffy != null && fluffy.IsHeldByOther()) return;   // someone's still playing with the body
        ResetHealth();                                           // a fresh one, back on its bed
        if (fluffy != null) fluffy.SnapHome();
    }

    /// <summary>Full health and alive again.</summary>
    public void ResetHealth()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        health = maxHealth;
        dead = false;
        RequestSerialization();
        Apply();
    }

    public int SecondsUntilRespawn()
    {
        return Mathf.Max(0, Mathf.CeilToInt((respawnMs - Networking.GetServerTimeInMilliseconds()) / 1000f));
    }
}

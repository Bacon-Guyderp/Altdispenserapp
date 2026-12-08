using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// One Fluffy's shared fight state: health, total hits, knock-outs and its biggest hit. Whoever
/// lands a hit takes ownership, writes the hit and serializes; everyone plays the effects when the
/// hit number changes. At 0 health that Fluffy is knocked out for a few seconds, then revives.
/// FluffBoard reads every manager for the score board.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffManager : UdonSharpBehaviour
{
    public FluffyTarget fluffy;
    public float maxHealth = 250f;
    public float koSeconds = 6f;

    [UdonSynced] public float health = 250f;
    [UdonSynced] public bool ko;
    [UdonSynced] public int totalHits, kos, hitSeq, koEndMs;
    [UdonSynced] public Vector3 lastPoint, lastDir;
    [UdonSynced] public float lastPower, lastDamage;
    [UdonSynced] public int lastKind;
    [UdonSynced] public float bestHit;
    [UdonSynced] public string bestName = "";

    // the local player's own stats against this Fluffy (not synced)
    public int myHits;
    public float myBest, myDamage;

    private int _seenSeq;
    private bool _seenKo;

    void Start()
    {
        if (Networking.IsOwner(gameObject)) health = maxHealth;
        _seenSeq = hitSeq;
        _seenKo = ko;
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
        if (ko) lastDamage = 0f;                   // already down: it still flies, but no damage
        else
        {
            lastDamage = damage;
            health -= damage;
            if (health <= 0f)
            {
                health = 0f;
                ko = true;
                kos++;
                koEndMs = Networking.GetServerTimeInMilliseconds() + (int)(koSeconds * 1000f);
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
        if (ko != _seenKo)
        {
            _seenKo = ko;
            fluffy.SetKO(ko, false);
        }
    }

    void Update()
    {
        if (ko && Networking.IsOwner(gameObject) && Networking.GetServerTimeInMilliseconds() - koEndMs >= 0) ResetHealth();
    }

    /// <summary>Full health and awake again.</summary>
    public void ResetHealth()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        health = maxHealth;
        ko = false;
        RequestSerialization();
        Apply();
    }

    public int SecondsUntilAwake()
    {
        return Mathf.Max(0, Mathf.CeilToInt((koEndMs - Networking.GetServerTimeInMilliseconds()) / 1000f));
    }
}

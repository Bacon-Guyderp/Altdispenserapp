using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// Shared fight state: health, total hits, knock-outs and the biggest hit. Whoever lands a hit
/// takes ownership, writes the hit and serializes; everyone plays the effects when the hit
/// number changes. At 0 health the fluff is knocked out for a few seconds, then revives.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffManager : UdonSharpBehaviour
{
    public FluffyTarget fluffy;
    public float maxHealth = 250f;
    public float koSeconds = 6f;
    public TextMeshPro board;
    public GameObject[] resettable;     // weapons and balls (each with VRCObjectSync)

    [UdonSynced] public float health = 250f;
    [UdonSynced] public bool ko;
    [UdonSynced] public int totalHits, kos, hitSeq, koEndMs;
    [UdonSynced] public Vector3 lastPoint, lastDir;
    [UdonSynced] public float lastPower, lastDamage;
    [UdonSynced] public int lastKind;
    [UdonSynced] public float bestHit;
    [UdonSynced] public string bestName = "";

    private int _seenSeq;
    private bool _seenKo;
    private int _myHits;
    private float _myBest, _myDamage;
    private float _boardTimer;

    void Start()
    {
        if (Networking.IsOwner(gameObject)) health = maxHealth;
        _seenSeq = hitSeq;
        _seenKo = ko;
        UpdateBoard();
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
        _myHits++;
        _myDamage += lastDamage;
        if (lastDamage > _myBest) _myBest = lastDamage;

        RequestSerialization();
        Apply();
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (fluffy != null)
        {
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
        UpdateBoard();
    }

    void Update()
    {
        if (ko && Networking.IsOwner(gameObject) && Networking.GetServerTimeInMilliseconds() - koEndMs >= 0)
        {
            ko = false;
            health = maxHealth;
            RequestSerialization();
            Apply();
        }
        _boardTimer -= Time.deltaTime;
        if (_boardTimer <= 0f) UpdateBoard();
    }

    /// <summary>Reset button: full health, ball home, weapons and balls back on their racks.</summary>
    public void ResetAll()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        health = maxHealth;
        ko = false;
        RequestSerialization();
        Apply();
        if (fluffy != null) fluffy.SnapHome();
        if (resettable == null) return;
        foreach (GameObject go in resettable)
        {
            if (!Utilities.IsValid(go)) continue;
            VRC_Pickup p = (VRC_Pickup)go.GetComponent(typeof(VRC_Pickup));
            if (p != null && p.IsHeld) continue;    // don't yank things out of people's hands
            VRCObjectSync s = (VRCObjectSync)go.GetComponent(typeof(VRCObjectSync));
            if (s == null) continue;
            Networking.SetOwner(me, go);
            s.Respawn();
        }
    }

    private void UpdateBoard()
    {
        _boardTimer = 0.5f;
        if (board == null) return;
        string state;
        if (ko)
        {
            int left = Mathf.Max(0, Mathf.CeilToInt((koEndMs - Networking.GetServerTimeInMilliseconds()) / 1000f));
            state = "<color=#ff5544>K.O.!</color>  back in " + left + "s";
        }
        else state = "Health  <color=#7CFC7C>" + Mathf.CeilToInt(health) + "</color> / " + Mathf.CeilToInt(maxHealth);
        string best = bestHit > 0f ? Mathf.RoundToInt(bestHit) + "  by " + bestName : "-";
        board.text =
            "<size=140%><b>FLUFF FIGHT</b></size>\n" +
            state + "\n" +
            "Hits " + totalHits + "    Knock-outs " + kos + "\n" +
            "Biggest hit  " + best + "\n" +
            "<color=#ffd84a>You: " + _myHits + " hits, " + Mathf.RoundToInt(_myDamage) + " damage, best " + Mathf.RoundToInt(_myBest) + "</color>";
    }
}

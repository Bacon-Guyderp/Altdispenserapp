using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// The bottomless pit. It loops back on itself: most things that fall in come flying back out of the
/// hole a few seconds later. But not everything.
///
///   Fluffys: past decideDepth it's decided. Usually it's held out of sight for a few seconds, then
///            spat back up out of the hole. Sometimes it's gone for good: it dies and lands back on its
///            bed (a fresh one respawns there). Run by the Fluffy's owner.
///   Players: each player handles themselves. Usually you're flung back out; sometimes you keep
///            falling and wake up at the spawn. And very rarely you come out somewhere else entirely
///            (FluffOtherSide).
///   Pickups: thrown weapons and balls come back out too, or now and then fall away and reappear
///            where they started (VRCObjectSync's respawn).
///
/// Counts what went in, what came back and what never did (synced).
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffPit : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public GameObject[] items;          // pickups that can be thrown in (each with Rigidbody + VRCObjectSync)
    public Transform rim;               // centre of the hole at ground level
    public Transform limbo;             // deep in the dark, where Fluffys wait before coming back
    public float radius = 2.4f;         // of the shaft
    public float decideDepth = 25f;     // how far down before its fate is decided
    public float returnDepth = 115f;    // a lost Fluffy is sent home from here
    [Range(0, 1)] public float fluffyReturnChance = 0.7f;
    [Range(0, 1)] public float playerReturnChance = 0.75f;
    [Range(0, 1)] public float itemReturnChance = 0.85f;
    public float minWait = 2f, maxWait = 14f;
    public TextMeshPro counter;
    public FluffOtherSide otherSide;    // very rarely, a falling player ends up here instead
    [Range(0, 1)] public float otherSideChance = 0.04f;
    public string[] backLines;          // what a Fluffy says when it comes back out

    [UdonSynced] public int thrownIn, cameBack, neverReturned;

    private int[] _state;               // 0 = nothing, 1 = waiting in limbo, 2 = lost
    private float[] _when;
    private bool[] _itemDecided;
    private bool _meDecided;

    void Start()
    {
        int n = fluffies != null ? fluffies.Length : 0;
        _state = new int[n];
        _when = new float[n];
        _itemDecided = new bool[items != null ? items.Length : 0];
        ShowCount();
    }

    private bool InShaft(Vector3 world, float below)
    {
        Vector3 p = world - rim.position;
        return p.y < -below && p.x * p.x + p.z * p.z < (radius + 0.6f) * (radius + 0.6f);
    }

    private float Depth(Vector3 world) { return rim.position.y - world.y; }

    void Update()
    {
        if (rim == null) return;
        UpdateFluffies();
        UpdateItems();
        UpdateMe();
    }

    // ---------------------------------------------------------------- Fluffys

    private void UpdateFluffies()
    {
        if (fluffies == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null) continue;
            bool mine = Networking.IsOwner(f.gameObject);
            if (_state[i] == 1)                                   // waiting down there
            {
                if (!mine) { _state[i] = 0; continue; }
                if (Time.time >= _when[i]) SpitOut(i, f);
                continue;
            }
            Vector3 pos = f.transform.position;
            if (!InShaft(pos, 1.5f)) { _state[i] = 0; continue; }
            if (!mine) continue;
            float depth = Depth(pos);
            if (_state[i] == 0 && depth > decideDepth)
            {
                if (Random.value < fluffyReturnChance)
                {
                    _state[i] = 1;
                    _when[i] = Time.time + Random.Range(minWait, maxWait);
                    f.HoldAt(limbo, 0f, Vector3.zero);
                    Count(1, 0, 0);
                }
                else
                {
                    _state[i] = 2;
                    if (f.manager != null && !f.manager.dead)    // exactly what it has left, so it doesn't top the "biggest hit" board
                        f.Damage(pos, Vector3.down, 0f, Mathf.Max(1f, f.manager.health), FluffyTarget.KindPit);
                    Count(1, 0, 1);
                }
            }
            if (_state[i] == 2 && depth > returnDepth)
            {
                f.SnapHome();                                     // lies dead on its bed until it respawns
                _state[i] = 0;
            }
        }
    }

    private void SpitOut(int i, FluffyTarget f)
    {
        _state[i] = 0;
        f.SummonTo(rim.position + Vector3.down * 1.5f);
        f.Release(Fling());
        if (backLines != null && backLines.Length > 0) f.Say(backLines[Random.Range(0, backLines.Length)]);
        Count(0, 1, 0);
    }

    /// <summary>Up out of the hole and off to one side, so it lands beside the pit, not back in it.</summary>
    private Vector3 Fling()
    {
        float a = Random.Range(0f, Mathf.PI * 2f);
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(2.5f, 4f) + Vector3.up * Random.Range(14f, 17f);
    }

    // ---------------------------------------------------------------- thrown pickups

    private void UpdateItems()
    {
        if (items == null) return;
        for (int i = 0; i < items.Length; i++)
        {
            GameObject go = items[i];
            if (!Utilities.IsValid(go)) continue;
            Vector3 pos = go.transform.position;
            if (!InShaft(pos, 1.5f)) { _itemDecided[i] = false; continue; }
            if (_itemDecided[i] || Depth(pos) < decideDepth || !Networking.IsOwner(go)) continue;
            VRC_Pickup p = (VRC_Pickup)go.GetComponent(typeof(VRC_Pickup));
            if (p != null && p.IsHeld) continue;
            _itemDecided[i] = true;
            if (Random.value < itemReturnChance)
            {
                go.transform.position = rim.position + Vector3.down * 1.5f;
                Rigidbody rb = (Rigidbody)go.GetComponent(typeof(Rigidbody));
                if (rb != null) { rb.velocity = Fling(); rb.angularVelocity = Random.insideUnitSphere * 6f; }
                VRCObjectSync s = (VRCObjectSync)go.GetComponent(typeof(VRCObjectSync));
                if (s != null) s.FlagDiscontinuity();
                Count(1, 1, 0);
            }
            else Count(1, 0, 1);   // it falls away and turns up back where it started
        }
    }

    // ---------------------------------------------------------------- you

    private void UpdateMe()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        Vector3 pos = me.GetPosition();
        if (!InShaft(pos, 1.5f) || Depth(pos) < 5f) { _meDecided = false; return; }   // also re-arms after being spat back up
        if (_meDecided || Depth(pos) < decideDepth) return;
        _meDecided = true;
        if (otherSide != null && Random.value < otherSideChance)
        {
            otherSide.Arrive();
            Count(1, 0, 1);
            return;
        }
        if (Random.value < playerReturnChance)
        {
            me.TeleportTo(rim.position + Vector3.down * 2f, me.GetRotation());
            SendCustomEventDelayedSeconds(nameof(LaunchMe), 0.1f);   // velocity after the teleport has landed
            Count(1, 1, 0);
        }
        else Count(1, 0, 1);       // keep falling: you'll wake up at the spawn
    }

    public void LaunchMe()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me)) me.SetVelocity(Fling());
    }

    // ---------------------------------------------------------------- counter

    private void Count(int inn, int back, int gone)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        thrownIn += inn;
        cameBack += back;
        neverReturned += gone;
        RequestSerialization();
        ShowCount();
    }

    public override void OnDeserialization() { ShowCount(); }

    private void ShowCount()
    {
        if (counter == null) return;
        counter.text = "<b>IN: " + thrownIn + "    CAME BACK: " + cameBack + "    NEVER RETURNED: " + neverReturned + "</b>\n" +
                       "<size=55%>Most things come back out. Some don't.</size>";
    }
}

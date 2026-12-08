using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A grabbable weapon (bat, frying pan, rubber chicken, boxing glove). While you hold it, its
/// tip is tracked and swinging it into any Fluffy counts as a hit. On desktop, click (Use)
/// to swing at the nearest Fluffy when you're close. Position is shared with VRCObjectSync.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffWeapon : UdonSharpBehaviour
{
    public FluffyTarget[] targets;
    public Transform tip;               // the business end
    public float hitRadius = 0.1f;      // size of the business end
    public float mult = 1.5f;           // damage and push multiplier
    public int kind = 1;                // FluffyTarget.Kind*
    public float minSpeed = 1.3f;

    private VRC_Pickup _pickup;
    private bool _held;
    private Vector3 _prevTip, _vel;
    private float _cool;
    private bool _armed = true;

    void Start()
    {
        _pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        if (tip == null) tip = transform;
    }

    public override void OnPickup()
    {
        _held = true;
        _prevTip = tip.position;
        _vel = Vector3.zero;
    }

    public override void OnDrop() { _held = false; }

    void Update()
    {
        if (!_held || targets == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 tp = tip.position;
        Vector3 raw = (tp - _prevTip) / dt;
        _prevTip = tp;
        if (raw.sqrMagnitude > 30f * 30f) { _vel = Vector3.zero; return; }   // teleported
        _vel = Vector3.Lerp(_vel, raw, 0.6f);
        _cool -= dt;

        // Test the tip and the middle of the weapon against the nearest Fluffy.
        FluffyTarget target = Nearest(tp);
        if (target == null) return;
        Vector3 c = target.transform.position;
        Vector3 mid = Vector3.Lerp(transform.position, tp, 0.5f);
        float dTip = Vector3.Distance(tp, c), dMid = Vector3.Distance(mid, c);
        bool useTip = dTip <= dMid;
        Vector3 p = useTip ? tp : mid;
        float d = useTip ? dTip : dMid;
        float reach = target.radius + hitRadius;
        if (d > reach + 0.12f) _armed = true;
        if (!_armed || _cool > 0f || d > reach) return;
        Vector3 v = useTip ? _vel : _vel * 0.6f;
        if (v.magnitude < minSpeed || Vector3.Dot(v, c - p) <= 0f) return;

        _armed = false;
        _cool = 0.3f;
        target.LocalHit(p, v, mult, kind);
        if (_pickup != null) _pickup.PlayHaptics();
    }

    /// <summary>Desktop swing: click while holding it near the fluff.</summary>
    public override void OnPickupUseDown()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || me.IsUserInVR() || _cool > 0f) return;
        Vector3 head = me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
        FluffyTarget target = Nearest(head);
        if (target == null) return;
        Vector3 c = target.transform.position;
        if (Vector3.Distance(head, c) > 2.6f) return;
        Vector3 dir = (c - head).normalized;
        _cool = 0.35f;
        target.LocalHit(c - dir * target.radius, dir * Random.Range(6f, 9f) + Vector3.up * 0.8f, mult, kind);
    }

    private FluffyTarget Nearest(Vector3 p)
    {
        FluffyTarget best = null;
        float bd = 1e9f;
        for (int i = 0; i < targets.Length; i++)
        {
            FluffyTarget t = targets[i];
            if (t == null) continue;
            float d = (t.transform.position - p).sqrMagnitude;
            if (d < bd) { bd = d; best = t; }
        }
        return best;
    }
}

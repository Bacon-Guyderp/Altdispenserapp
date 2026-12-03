using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Sends each shot of its gun to everyone (manual sync, on a child of the gun because the gun itself
/// syncs continuously). Every player plays the shot's effects, then checks for themselves whether any
/// pellet hit their own body, with a clear line of fire, and takes the damage.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCPGunNet : UdonSharpBehaviour
{
    public SCPGun gun;
    public SCPFacility facility;

    [UdonSynced] public Vector3 origin, dir, up;
    [UdonSynced] public int seed, pellets, damage, seq;
    [UdonSynced] public float spread, range;
    [UdonSynced] public string shooter = "", weapon = "";

    private int _last;
    private bool _init;

    public void Send(Vector3 o, Vector3 d, Vector3 u, int s, int n, float spr, int dmg, float rng, string w)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(lp, gameObject);
        origin = o; dir = d; up = u; seed = s; pellets = n; spread = spr; damage = dmg; range = rng; weapon = w;
        shooter = lp != null ? lp.displayName : "someone";
        seq++;
        _last = seq;
        _init = true;
        RequestSerialization();
    }

    public override void OnDeserialization()
    {
        if (!_init) { _init = true; _last = seq; return; }   // joining late: don't replay an old shot
        if (seq == _last) return;
        _last = seq;
        if (gun != null) gun.RemoteShot(origin, dir, up, seed, pellets, spread, range);
        CheckMe();
    }

    private void CheckMe()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        SCPPlayer p = facility != null ? facility.player : null;
        if (lp == null || p == null || gun == null) return;
        if (facility != null && !facility.friendlyFire) return;
        Vector3 feet = lp.GetPosition();
        float head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position.y - feet.y + 0.15f;
        if (head < 0.8f || head > 2.6f) head = 1.85f;
        float radius = pellets > 1 ? 0.35f : 0.3f;
        int total = 0;
        for (int i = 0; i < pellets; i++)
        {
            Vector3 d = gun.PelletDir(dir, up, seed, i, spread);
            float t = HitDistance(origin, d, feet, head, radius);
            if (t < 0f || t > range) continue;
            if (Physics.Raycast(origin, d, t - 0.2f, 1, QueryTriggerInteraction.Ignore)) continue;   // a wall in the way
            total += damage;
        }
        if (total > 0) p.Damage(total, shooter + "'s " + weapon.ToLower());
    }

    /// <summary>How far along the ray it passes through an upright capsule at feet, or -1.</summary>
    private float HitDistance(Vector3 o, Vector3 d, Vector3 feet, float height, float r)
    {
        Vector2 dh = new Vector2(d.x, d.z);
        Vector2 rel = new Vector2(feet.x - o.x, feet.z - o.z);
        float dd = dh.sqrMagnitude;
        float t;
        if (dd < 0.0001f)
        {
            // straight up or down
            if (rel.magnitude > r) return -1f;
            t = d.y < 0f ? (o.y - (feet.y + height)) : (feet.y - o.y);
            return t < 0f ? -1f : t;
        }
        t = Vector2.Dot(rel, dh) / dd;            // closest approach, horizontally
        if (t < 0f) return -1f;
        Vector2 closest = dh * t - rel;
        if (closest.magnitude > r) return -1f;
        float y = o.y + d.y * t;
        if (y < feet.y - 0.1f || y > feet.y + height) return -1f;
        return t;                                   // d is normalized, so t is a distance
    }
}

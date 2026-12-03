using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>
/// A firearm (pistol, SMG, assault rifle, shotgun). Pick it up and:
///   pull the trigger (click) to fire; hold it for automatic weapons
///   reload: press R on desktop, or point the gun at the floor and pull the trigger in VR,
///           or just pull the trigger on an empty magazine
///   ammo crates (a button) refill the reserve of the gun in your hand
///
/// Hits on SCPs are worked out here, by the shooter. Hits on players are worked out by each
/// player for themselves (SCPGunNet sends every shot to everyone), so nobody needs colliders
/// on other people's avatars.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
public class SCPGun : UdonSharpBehaviour
{
    public SCPFacility facility;
    public SCPGunNet net;
    public string gunName = "Pistol";
    public int damage = 20;             // per bullet / pellet, against people (100 HP)
    public int scpHits = 1;             // how much one trigger pull wears an SCP down
    public float fireDelay = 0.2f;
    public int magSize = 12, reserveMax = 48;
    public float reloadTime = 1.6f;
    public float spread = 0.6f;         // degrees
    public int pellets = 1;
    public bool automatic;
    public float range = 60f;
    public Transform muzzle;            // +z forward
    public LineRenderer[] tracers;      // one per pellet (extra pellets share the last one)
    public GameObject flash;
    public AudioSource shotSound, reloadSound, drySound;
    public TextMeshPro ammoText;

    [UdonSynced] public int ammo = 12;
    [UdonSynced] public int reserve = 48;

    private bool _trigger, _reloading;
    private float _next, _reloadEnd, _fxOff;
    private int _shownAmmo = -1, _shownReserve = -1;
    private bool _shownReload;
    private int _seed = 1;

    private SCPPlayer Me() { return facility != null ? facility.player : null; }

    void Start()
    {
        RefreshText();
    }

    public override void OnPickup()
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        if (net != null && !Networking.IsOwner(net.gameObject)) Networking.SetOwner(Networking.LocalPlayer, net.gameObject);
        SCPPlayer p = Me();
        if (p != null) p.Show("<b>" + gunName + "</b>  " + ammo + " / " + reserve
            + "\nTrigger: fire" + (automatic ? " (hold)" : "") + ".  Reload: <b>R</b> on desktop, or aim at the floor and pull the trigger in VR.");
    }

    public override void OnDrop() { _trigger = false; }

    public override void OnPickupUseDown()
    {
        _trigger = true;
        // VR reload gesture: gun pointing at the floor
        Transform m = muzzle != null ? muzzle : transform;
        if (m.forward.y < -0.75f && ammo < magSize) { StartReload(); return; }
        TryFire();
    }

    public override void OnPickupUseUp() { _trigger = false; }

    private bool HeldLocally()
    {
        VRC_Pickup pk = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        return pk != null && pk.IsHeld && pk.currentPlayer != null && pk.currentPlayer.isLocal;
    }

    private void TryFire()
    {
        if (_reloading || Time.time < _next) return;
        if (ammo <= 0)
        {
            _next = Time.time + 0.3f;
            if (drySound != null) drySound.Play();
            if (reserve > 0) StartReload();
            else { SCPPlayer p = Me(); if (p != null) p.Show("Out of ammo. Find an ammo crate."); }
            return;
        }
        _next = Time.time + fireDelay;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        ammo--;
        Shoot();
    }

    private void StartReload()
    {
        if (_reloading || reserve <= 0 || ammo >= magSize) return;
        _reloading = true;
        _reloadEnd = Time.time + reloadTime;
        if (reloadSound != null) reloadSound.Play();
    }

    private void FinishReload()
    {
        _reloading = false;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        int need = magSize - ammo;
        int take = need < reserve ? need : reserve;
        ammo += take;
        reserve -= take;
    }

    /// <summary>The direction of pellet i for a given shot seed. Shooter and victims use the same numbers.</summary>
    public Vector3 PelletDir(Vector3 dir, Vector3 up, int seed, int i, float spr)
    {
        if (spr <= 0f) return dir;
        // small numbers only: no integer overflow in Udon
        int a = (seed % 9973) * 31 + i * 7919 + 7;
        float ang = ((a * 37) % 3600) / 10f;
        float rad = Mathf.Sqrt(((a * 53 + 17) % 1000) / 1000f) * spr;
        Vector3 side = Vector3.Cross(dir, up);
        if (side.sqrMagnitude < 0.001f) side = Vector3.Cross(dir, Vector3.right);
        side.Normalize();
        Vector3 off = Quaternion.AngleAxis(ang, dir) * side;
        return (Quaternion.AngleAxis(rad, off) * dir).normalized;
    }

    private void Shoot()
    {
        Transform m = muzzle != null ? muzzle : transform;
        Vector3 origin = m.position, dir = m.forward, up = m.up;
        _seed = Random.Range(1, 1000000);
        SCPPlayer p = Me();
        SCPEntity hitEntity = null;
        SCPObject hitObject = null;
        for (int i = 0; i < pellets; i++)
        {
            Vector3 d = PelletDir(dir, up, _seed, i, spread);
            float len = range;
            SCPEntity e = null;
            SCPObject o = null;
            RaycastHit[] hits = Physics.RaycastAll(origin, d, range, -1, QueryTriggerInteraction.Collide);
            float best = range;
            for (int k = 0; k < hits.Length; k++)
            {
                Collider c = hits[k].collider;
                if (c == null || hits[k].distance >= best) continue;
                if (c.transform.IsChildOf(transform)) continue;
                SCPEntity he = c.GetComponent<SCPEntity>();
                SCPObject ho = c.GetComponent<SCPObject>();
                if (he != null || ho != null) { best = hits[k].distance; e = he; o = ho; continue; }
                if (!c.isTrigger && c.gameObject.layer == 0) { best = hits[k].distance; e = null; o = null; }
            }
            len = best;
            if (e != null) hitEntity = e;
            if (o != null) hitObject = o;
            Tracer(i, origin, origin + d * len);
        }
        Effects();
        if (net != null) net.Send(origin, dir, up, _seed, pellets, spread, damage, range, gunName);
        if (hitEntity != null) hitEntity.ShotByGun(p, scpHits);
        else if (hitObject != null) hitObject.Shot(p);
    }

    private void Tracer(int i, Vector3 a, Vector3 b)
    {
        if (tracers == null || tracers.Length == 0) return;
        LineRenderer lr = tracers[i < tracers.Length ? i : tracers.Length - 1];
        if (lr == null) return;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
        lr.enabled = true;
    }

    private void Effects()
    {
        if (shotSound != null) shotSound.Play();
        if (flash != null) flash.SetActive(true);
        _fxOff = Time.time + 0.06f;
    }

    /// <summary>Someone else's shot (from SCPGunNet): sound, flash and tracers only.</summary>
    public void RemoteShot(Vector3 origin, Vector3 dir, Vector3 up, int seed, int n, float spr, float rng)
    {
        for (int i = 0; i < n; i++)
        {
            Vector3 d = PelletDir(dir, up, seed, i, spr);
            float len = rng;
            RaycastHit h;
            if (Physics.Raycast(origin, d, out h, rng, 1, QueryTriggerInteraction.Ignore)) len = h.distance;
            Tracer(i, origin, origin + d * len);
        }
        Effects();
    }

    /// <summary>Ammo crate.</summary>
    public void Refill()
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        reserve = reserveMax;
        if (reloadSound != null) reloadSound.Play();
    }

    public void ResetHome()
    {
        VRC_Pickup pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        if (pickup != null && pickup.IsHeld && !pickup.currentPlayer.isLocal) return;
        if (pickup != null && pickup.IsHeld) pickup.Drop();
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        ammo = magSize;
        reserve = reserveMax;
        _reloading = false;
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.Respawn();
    }

    private void RefreshText()
    {
        if (ammoText == null) return;
        _shownAmmo = ammo;
        _shownReserve = reserve;
        _shownReload = _reloading;
        ammoText.text = _reloading ? "<size=70%>RELOAD</size>" : (ammo == 0 ? "<color=#ff5050>0</color>" : ammo.ToString()) + "<size=60%> / " + reserve + "</size>";
    }

    void Update()
    {
        if (Time.time > _fxOff)
        {
            if (flash != null && flash.activeSelf) flash.SetActive(false);
            if (tracers != null)
                for (int i = 0; i < tracers.Length; i++)
                    if (tracers[i] != null && tracers[i].enabled) tracers[i].enabled = false;
        }
        if (_reloading && Time.time > _reloadEnd) FinishReload();
        if (ammo != _shownAmmo || reserve != _shownReserve || _reloading != _shownReload) RefreshText();
        if (!HeldLocally()) { _trigger = false; return; }
        if (Input.GetKeyDown(KeyCode.R)) StartReload();
        if (_trigger && automatic) TryFire();
    }
}

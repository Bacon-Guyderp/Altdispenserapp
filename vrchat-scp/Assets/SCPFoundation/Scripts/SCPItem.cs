using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>
/// Grabbable equipment used in recontainment procedures:
///   stungun  pull the trigger (click) to fire at an SCP: sedates SCP-049, wears down SCP-682, SCP-939
///            and the hunters of the east wings (SCP-035, 076, 966, 3199)
///   extinguisher  pull the trigger to spray: the only thing that puts out SCP-457
///   bag      the head bag for SCP-096
///   candy    SCP-999 follows whoever gives it candy
///   decoy    pull the trigger to switch it on: it beeps for 25 s and SCP-939 goes to the noise
///   pill     an SCP-500 pill: pull the trigger to take it (cures SCP-049's Pestilence)
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
public class SCPItem : UdonSharpBehaviour
{
    public SCPFacility facility;
    public string itemType = "stungun";
    public Transform muzzle;            // stun gun: where shots come from (+z forward)
    public LineRenderer beam;           // stun gun: shot flash
    public AudioSource sound;           // stun gun zap / decoy beeps
    public Renderer indicator;          // decoy: lights up while it's on
    public Material indicatorOn, indicatorOff;

    [UdonSynced] public bool active;    // decoy beeping
    private float _activeUntil, _nextShot, _beamOff, _nextBeep;
    private bool _shownActive;

    public override void OnPickupUseDown()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (itemType == "stungun" || itemType == "extinguisher") Fire(p);
        else if (itemType == "decoy")
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
            active = true;
            _activeUntil = Time.time + 25f;
            if (p != null) p.Show("Sound decoy <b>ON</b> for 25 seconds. Throw it where you want SCP-939 to go.");
        }
        else if (itemType == "pill")
        {
            if (p != null) p.TakePill();
            ResetHome();
        }
        else if (p != null)
        {
            if (itemType == "bag") p.Show("Head bag: sneak up on SCP-096 while it is calm, without seeing its face, and press <b>Bag</b> on it.");
            else if (itemType == "candy") p.Show("Candy: hold it and press <b>Give Candy</b> on SCP-999.");
        }
    }

    public override void OnPickup()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (p == null) return;
        if (itemType == "stungun") p.Show("<b>Stun gun</b>\nPull the trigger (click) to fire at an SCP.");
        else if (itemType == "extinguisher") p.Show("<b>Fire extinguisher</b>\nPull the trigger (click) to spray. Puts out SCP-457.");
        else if (itemType == "decoy") p.Show("<b>Sound decoy</b>\nPull the trigger (click) to switch it on, then throw it.");
        else if (itemType == "pill") p.Show("<b>SCP-500 pill</b>\nPull the trigger (click) to take it.");
        else if (itemType == "bag") p.Show("<b>Head bag</b> for SCP-096.");
        else if (itemType == "candy") p.Show("<b>Candy</b> for SCP-999.");
    }

    private void Fire(SCPPlayer p)
    {
        if (Time.time < _nextShot) return;
        _nextShot = Time.time + (itemType == "extinguisher" ? 0.4f : 0.6f);
        Transform m = muzzle != null ? muzzle : transform;
        Vector3 origin = m.position, dir = m.forward;
        float range = itemType == "extinguisher" ? 8f : 30f;
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, range, -1, QueryTriggerInteraction.Collide);
        SCPEntity target = null;
        float wall = range, best = range;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            SCPEntity e = c.GetComponent<SCPEntity>();
            if (e != null) { if (hits[i].distance < best) { best = hits[i].distance; target = e; } continue; }
            int layer = c.gameObject.layer;
            if (!c.isTrigger && layer == 0 && hits[i].distance < wall) wall = hits[i].distance;
        }
        if (target != null && best > wall) target = null;
        float len = target != null ? best : wall;
        if (beam != null)
        {
            beam.SetPosition(0, origin);
            beam.SetPosition(1, origin + dir * len);
            beam.enabled = true;
            _beamOff = Time.time + 0.08f;
        }
        if (sound != null) sound.Play();
        if (target != null) target.ShotWith(p, itemType);
    }

    void Update()
    {
        if (beam != null && beam.enabled && Time.time > _beamOff) beam.enabled = false;
        if (itemType != "decoy") return;
        if (active && Networking.IsOwner(gameObject) && _activeUntil > 0f && Time.time > _activeUntil) { active = false; _activeUntil = 0f; }
        if (active && _activeUntil == 0f && Networking.IsOwner(gameObject)) _activeUntil = Time.time + 10f;   // inherited a running decoy
        if (active != _shownActive)
        {
            _shownActive = active;
            if (indicator != null) indicator.sharedMaterial = active ? indicatorOn : indicatorOff;
        }
        if (active && sound != null && Time.time > _nextBeep)
        {
            _nextBeep = Time.time + 0.9f;
            sound.Play();
        }
    }

    public bool IsHeld()
    {
        VRC_Pickup pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        return pickup != null && pickup.IsHeld;
    }

    public void ResetHome()
    {
        VRC_Pickup pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        if (pickup != null && pickup.IsHeld && !pickup.currentPlayer.isLocal) return;
        if (pickup != null && pickup.IsHeld) pickup.Drop();
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        active = false;
        _activeUntil = 0f;
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.Respawn();
    }
}

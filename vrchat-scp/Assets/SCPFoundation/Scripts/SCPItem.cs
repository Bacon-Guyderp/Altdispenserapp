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
///   food     something from SCP-294, 261, 458 or 426: pull the trigger to eat/drink it (see SCPPlayer.Consume)
///   junk     whatever SCP-1162 hands you
///   key      SCP-005: opens any door, even during lockdown
///   camera   SCP-978: photograph someone to see what they want most. Never near SCP-895.
///   bell     SCP-662: ring it and Mr. Deeds opens the nearest door for you (or brings you tea)
///   ring     SCP-714: while you hold it you are drowsy (slower) but immune to SCP-049's Pestilence
///   medkit   pull the trigger to heal to full HP
///   cap      SCP-268: while you hold it, SCPs ignore you
///   ball     SCP-018: throw it. It speeds up on every bounce, and hurts anyone it hits fast
///   mask     SCP-1499: pull the trigger to put it on (and again to take it off)
///   telekill SCP-148: hold it and SCP-012, 055, 895 and 1981 can't touch your mind
///   cowbell  SCP-513: ringing it gets you haunted for a minute
///   part     an everyday object to put in SCP-914 (or something 914 made). label is "Name|description";
///            with an effect it can be used once (pull the trigger), then it goes back to 914's stash
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]   // position is VRCObjectSync's job; the decoy uses events
public class SCPItem : UdonSharpBehaviour
{
    public SCPFacility facility;
    public string itemType = "stungun";
    public Transform muzzle;            // stun gun: where shots come from (+z forward)
    public LineRenderer beam;           // stun gun: shot flash
    public AudioSource sound;           // stun gun zap / decoy beeps
    public Renderer indicator;          // decoy: lights up while it's on
    public Material indicatorOn, indicatorOff;
    public string effect = "";          // food: what it does to you
    public string label = "";           // food / junk: what it is
    public Transform hazard;            // camera: SCP-895, which kills anyone who photographs near it
    public string refineKey = "";       // what SCP-914 sees it as (its recipe), if not its itemType
    public string cloneKey = "";        // what kind of object it is exactly (SCP-038 grows a copy of the same kind)

    [System.NonSerialized] public bool active;    // decoy beeping (set on everyone by a network event)
    private float _activeUntil, _nextShot, _beamOff;
    private bool _shownActive;

    public override void OnPickupUseDown()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (itemType == "stungun" || itemType == "extinguisher") Fire(p);
        else if (itemType == "decoy")
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(NetDecoyOn));
            if (p != null) p.Show("Sound decoy <b>ON</b> for 25 seconds. Throw it where you want SCP-939 to go.");
        }
        else if (itemType == "pill")
        {
            if (p != null) p.TakePill();
            ResetHome();
        }
        else if (itemType == "food")
        {
            if (p != null) p.Consume(effect, label);
            if (sound != null) sound.Play();
            ResetHome();                // eaten: back to its machine
        }
        else if (itemType == "key")
        {
            if (facility != null) facility.UseCardNear(transform.position, 5);
        }
        else if (itemType == "camera") Photo(p);
        else if (itemType == "bell") Ring(p);
        else if (itemType == "ring")
        {
            if (p != null) p.Show("SCP-714 makes you drowsy while you hold it, but SCP-049 can't infect you.");
        }
        else if (itemType == "medkit")
        {
            if (p != null) { p.HealHp(); p.Show("<color=#60ff60>Medkit used: you're back to full health.</color>"); }
            if (sound != null) sound.Play();
            ResetHome();
        }
        else if (itemType == "mask") { if (p != null) p.UseMask(); }
        else if (itemType == "cowbell")
        {
            if (Time.time < _nextUse) return;
            _nextUse = Time.time + 3f;
            if (sound != null) sound.Play();
            if (p != null) p.Haunt();
        }
        else if (itemType == "cap") { if (p != null) p.Show("Nobody seems to notice you. Not even the SCPs."); }
        else if (itemType == "coat") { if (p != null) p.Show("You look like one perfectly normal adult. Very tall. Very normal."); }
        else if (itemType == "telekill") { if (p != null) p.Show("The alloy is cold. Your thoughts feel very quiet."); }
        else if (itemType == "ball") { if (p != null) p.Show("Throw it, then get out of the way."); }
        else if (itemType == "junk")
        {
            if (p != null) p.Show(label);
        }
        else if (itemType == "part")
        {
            if (p == null) return;
            if (effect == "") { p.Show("<b>" + PartName() + "</b>\n" + PartText()); return; }
            string msg = "<b>" + PartName() + "</b>\n";
            if (effect == "speed") { p.StartEffect("speed", 45f); msg += "<color=#ffd040>Everything around you seems to slow down. You're faster.</color>"; }
            else if (effect == "protect") { p.Protect(20f); msg += "<color=#ffe080>You call heads. Heads. For 20 seconds, nothing can hurt you.</color>"; }
            else if (effect == "haunt") { p.Haunt(); msg += "<color=#b090b0>It says your name. Then it says where you are.</color>"; }
            else if (effect == "heal") { p.HealHp(); msg += "<color=#60ff60>You feel completely better.</color>"; }
            p.ShowFor(msg + "\n<size=70%>It crumbles away.</size>", 6f);
            if (sound != null) sound.Play();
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
        else if (itemType == "food") p.Show("<b>" + label + "</b>\nPull the trigger (click) to eat or drink it.");
        else if (itemType == "junk") p.Show("<b>From SCP-1162</b>\n" + label);
        else if (itemType == "key") p.Show("<b>SCP-005</b>, the skeleton key.\nIt opens any door, even during a lockdown. Hold it and press a door.");
        else if (itemType == "camera") p.Show("<b>SCP-978</b>, the desire camera.\nPoint it at someone and pull the trigger (click).");
        else if (itemType == "bell") p.Show("<b>SCP-662</b>, the butler's bell.\nPull the trigger (click) to ring for Mr. Deeds.");
        else if (itemType == "ring") p.Show("<b>SCP-714</b>, the jaded ring.\nWhile you hold it you're drowsy and slow, but immune to SCP-049.");
        else if (itemType == "medkit") p.Show("<b>Medkit</b>\nPull the trigger (click) to heal to full HP.");
        else if (itemType == "cap") p.Show("<b>SCP-268</b>, the Cap of Neglect.\nWhile you hold it, SCPs (and other people) don't notice you.");
        else if (itemType == "ball") p.Show("<b>SCP-018</b>, the Super Ball.\nEvery bounce makes it faster. <color=#ff6060>Do not throw it hard.</color>");
        else if (itemType == "mask") p.Show("<b>SCP-1499</b>, the gas mask.\nPull the trigger (click) to put it on.");
        else if (itemType == "telekill") p.Show("<b>SCP-148</b>, the Telekill alloy.\nWhile you hold it, mind-affecting SCPs (012, 055, 895, 1981) can't affect you.");
        else if (itemType == "cowbell") p.Show("<b>SCP-513</b>, a cowbell.\nDon't ring it.");
        else if (itemType == "part") p.Show("<b>" + PartName() + "</b>\n" + PartText());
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
            SendCustomEventDelayedSeconds(nameof(_BeamOff), 0.1f);
        }
        if (sound != null) sound.Play();
        if (target != null) target.ShotWith(p, itemType);
    }

    private float _nextUse;
    private string[] _desires = new string[] { "asleep on a sunny beach", "holding a Level 5 keycard", "eating an enormous sandwich",
        "at home, in bed, far away from here", "shaking hands with the O5 Council", "running out of the front gate",
        "surrounded by puppies", "in a quiet office with no SCPs in it" };

    /// <summary>SCP-978: shows what the person in front of the lens wants most (or you, if nobody).</summary>
    private void Photo(SCPPlayer p)
    {
        if (p == null || Time.time < _nextUse) return;
        _nextUse = Time.time + 2f;
        if (sound != null) sound.Play();
        if (hazard != null && Vector3.Distance(transform.position, hazard.position) < 12f && !p.Shielded())
        {
            p.Die("SCP-895 (it disrupted the photo, and you)");
            return;
        }
        // the flash: SCP-280 can't stand a sudden bright light
        if (facility != null && facility.entities != null)
            for (int i = 0; i < facility.entities.Length; i++)
            {
                SCPEntity e = facility.entities[i];
                if (e == null || !e.FearsLight()) continue;
                Vector3 te = e.transform.position + Vector3.up - transform.position;
                if (te.magnitude < 15f && Vector3.Angle(transform.forward, te) < 30f) e.Flash();
            }
        VRCPlayerApi[] all = new VRCPlayerApi[100];
        VRCPlayerApi.GetPlayers(all);
        int n = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi best = null;
        float bestAngle = 15f;
        Vector3 o = transform.position, fwd = transform.forward;
        for (int i = 0; i < n && i < all.Length; i++)
        {
            VRCPlayerApi pl = all[i];
            if (pl == null || !pl.IsValid() || pl.isLocal) continue;
            Vector3 to = pl.GetPosition() + Vector3.up * 1.2f - o;
            if (to.magnitude > 20f) continue;
            float a = Vector3.Angle(fwd, to);
            if (a < bestAngle) { bestAngle = a; best = pl; }
        }
        string desire = _desires[Random.Range(0, _desires.Length)];
        p.ShowFor("<b>SCP-978</b>: the photo develops.\n" + (best != null ? "It shows <b>" + best.displayName + "</b> " : "It shows <b>you</b> ") + desire + ".", 6f);
    }

    /// <summary>SCP-662: Mr. Deeds opens the nearest door for you, or brings you tea.</summary>
    private void Ring(SCPPlayer p)
    {
        if (p == null || Time.time < _nextUse) return;
        _nextUse = Time.time + 10f;
        if (sound != null) sound.Play();
        SCPDoor d = facility != null ? facility.NearestDoor(transform.position, 4f) : null;
        if (d == null) { p.Consume("speed", "a cup of tea, brought by Mr. Deeds the butler"); return; }
        if (d.kind == SCPDoor.KIND_CELL) { p.Show("Mr. Deeds appears. \"I'm afraid containment cells are not my department.\""); return; }
        if (d.IsLocked()) { p.Show("Mr. Deeds appears. \"The lockdown, I'm afraid. Even I must respect it.\""); return; }
        if (d.isOpen) { p.Show("Mr. Deeds appears, sees the door is already open, bows and leaves."); return; }
        d.SetOpen(true);
        p.Show("Mr. Deeds appears and opens <b>" + d.doorName + "</b> for you. \"Will that be all?\"");
    }

    /// <summary>Moves it (a machine dispensing it). Takes ownership.</summary>
    public void MoveTo(Vector3 pos, Quaternion rot)
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.FlagDiscontinuity();
        transform.SetPositionAndRotation(pos, rot);
        Rigidbody rb = (Rigidbody)GetComponent(typeof(Rigidbody));
        if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }

    // ------------------------------------------------------------------ SCP-018

    private Vector3 _lastPos;
    private float _speed, _nextBounceHurt;

    void OnCollisionEnter(Collision c)
    {
        if (itemType != "ball" || !Networking.IsOwner(gameObject) || IsHeld()) return;
        Rigidbody rb = (Rigidbody)GetComponent(typeof(Rigidbody));
        if (rb == null) return;
        float v = rb.velocity.magnitude;
        if (v < 1.5f) return;                               // rolling to a stop
        float nv = Mathf.Min(v * 1.25f, 25f);
        rb.velocity = rb.velocity * (nv / v);
        if (sound != null && v > 3f) sound.Play();
    }

    // No per-frame Update on items (there are hundreds): a bouncing ball runs its own frame loop, a beeping decoy
    // a slow tick, and the beam turns itself off with a delayed event.
    void Start()
    {
        if (itemType == "ball") SendCustomEventDelayedSeconds(nameof(_BallFrame), Random.Range(0.1f, 0.5f));
    }

    public void _BeamOff()
    {
        if (beam != null && Time.time >= _beamOff) beam.enabled = false;
    }

    public void _BallFrame()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        Vector3 pos = transform.position;
        if (lp == null || (lp.GetPosition() - pos).sqrMagnitude > 900f)
        {
            // nowhere near us: it can't hit us, so check again in a while
            _lastPos = pos;
            _speed = 0f;
            SendCustomEventDelayedSeconds(nameof(_BallFrame), 0.5f);
            return;
        }
        BallUpdate();
        SendCustomEventDelayedFrames(nameof(_BallFrame), 1);
    }

    private void BallUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 pos = transform.position;
        _speed = Mathf.Lerp(_speed, (pos - _lastPos).magnitude / dt, 0.5f);
        _lastPos = pos;
        if (_speed < 12f || IsHeld() || Time.time < _nextBounceHurt) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        SCPPlayer p = facility != null ? facility.player : null;
        if (lp == null || p == null) return;
        Vector3 feet = lp.GetPosition();
        Vector3 q = new Vector3(feet.x, Mathf.Clamp(pos.y, feet.y, feet.y + 1.8f), feet.z);
        if ((q - pos).magnitude > 0.5f) return;
        _nextBounceHurt = Time.time + 0.5f;
        p.Damage(Mathf.RoundToInt(_speed * 1.5f), "SCP-018");
    }

    public void NetDecoyOn()
    {
        bool was = active;
        active = true;
        _activeUntil = Time.time + 25f;
        ShowDecoy();
        if (!was) _DecoyTick();
        SCPPlayer p = facility != null ? facility.player : null;
    }

    public void NetDecoyOff()
    {
        active = false;
        _activeUntil = 0f;
        ShowDecoy();
    }

    public void _DecoyTick()
    {
        if (!active) return;
        if (Time.time > _activeUntil) { active = false; ShowDecoy(); return; }
        if (sound != null) sound.Play();
        SendCustomEventDelayedSeconds(nameof(_DecoyTick), 0.9f);
    }

    private void ShowDecoy()
    {
        if (active == _shownActive) return;
        _shownActive = active;
        if (indicator != null) indicator.sharedMaterial = active ? indicatorOn : indicatorOff;
    }

    /// <summary>A part's name and description (label is "Name|description").</summary>
    public string PartName()
    {
        int k = label.IndexOf("|");
        return k < 0 ? label : label.Substring(0, k);
    }

    public string PartText()
    {
        int k = label.IndexOf("|");
        return k < 0 ? "" : label.Substring(k + 1);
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
        if (active) SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(NetDecoyOff));
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.Respawn();
    }
}

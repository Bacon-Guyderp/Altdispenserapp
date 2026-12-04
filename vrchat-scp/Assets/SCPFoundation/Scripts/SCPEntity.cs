using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// One SCP that can breach: SCP-173, 096, 049, 106, 682, 939, 999 or 131 (set by <see cref="kind"/>),
/// or a "generic" SCP (kind KGEN) whose behaviour comes from data: how it moves (hunts, stalks like a
/// statue, follows people around, runs away) and how it is recontained (subdue it and escort it,
/// lead it home, restrain it while it is watched, or catch it).
///
/// Whoever owns this object simulates it (moves it, picks targets, runs its timers) and the
/// state is shared with everyone. Each player checks for themselves whether it has caught
/// them. Pressing it, shooting it or using a console runs its recontainment procedure.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
public class SCPEntity : UdonSharpBehaviour
{
    // kinds
    public const int K173 = 0, K096 = 1, K049 = 2, K106 = 3, K682 = 4, K939 = 5, K999 = 6, K131 = 7, KGEN = 10;
    // generic SCPs: how they move...
    public const int AI_HUNT = 0, AI_STATUE = 1, AI_FRIEND = 2, AI_FLEE = 3;
    // ...and how they are recontained
    public const int R_SUBDUE = 0, R_FOLLOW = 1, R_RESTRAIN = 2, R_CATCH = 3, R_NONE = 4;   // R_NONE: Apollyon, only a Thaumiel SCP stops it
    // states
    public const int CONTAINED = 0, BREACHED = 1, STUNNED = 2, ENRAGED = 3, LURED = 4, FOLLOWING = 5, TRIGGERED = 6;

    public SCPFacility facility;
    public SCPNav nav;
    public string scpId = "173";
    public int kind;
    public string objectClass = "Euclid";
    public string title = "";
    public Vector3 homePos;
    public float homeYaw;
    public Vector3 cellMin, cellMax;        // the cell's floor area (world x/z)
    public string homeZone = "LCZ";
    public SCPDoor[] cellDoors;
    public Transform visual;                // animated model
    public ParticleSystem fx;               // SCP-457's fire, SCP-017's smoke (stops while it's subdued)
    private bool _fxOn = true;
    public Transform face;                  // SCP-096: the face you must not see; others: eye height
    public TextMeshPro[] statusLabels;      // plaques and consoles
    public AudioSource voice;               // scream / growl / scrape

    // generic SCPs (kind KGEN)
    public int aiMode, reconMode;
    public bool lethal;                     // touching it kills (otherwise touchText is shown)
    public bool appearsBehind;              // SCP-650: now and then it turns up right behind someone, anywhere in the site
    public bool infects;                    // lethal, but by infection: you have 45 s to find SCP-500
    public bool regenerates;
    public bool needsSight = true;          // hunters: only chase players they can see
    public int genHp = 1;                   // hits needed to subdue it
    public float chaseSpeed = 3f, wanderSpeed = 1.4f, senseRange = 15f, touchRange = 1.3f;
    public string weapon = "stungun";       // what subdues it: stungun | extinguisher
    public string touchText = "", deathCause = "", followText = "";

    [UdonSynced] public int state;
    [UdonSynced] public Vector3 netPos;
    [UdonSynced] public float netYaw;
    [UdonSynced] public int targetId = -1;
    [UdonSynced] public bool observed;
    [UdonSynced] public int hp;
    [UdonSynced] public int restraint;
    [UdonSynced] public bool roused;        // contained, but someone walked into its cell

    // procedural animation (every client works it out from how the SCP actually moves)
    private Vector3 _lastPos, _postPos, _postRot, _visualScale = Vector3.one;
    private float _vel, _phase, _lastYaw, _yawRate, _nextPace;

    // owner-only simulation
    private float _nextBehind;
    private float _stateEnd, _nextThink, _nextRepath, _nextDoorCheck, _stuckCheck, _nextStep, _regen;
    private Vector3 _goal;
    private bool _hasGoal, _goalIsWander;
    private int[] _path;
    private int _pathLen, _pathIdx;
    private VRCPlayerApi[] _players;
    private int _playerCount;
    // local
    private float _touchCooldown, _nextLabel, _animT;
    private int _shownState = -1;
    private Vector3 _visualBase;
    private bool _init;

    private const int LOS_MASK = 1;   // Default layer: walls, floors, doors

    void Start()
    {
        _path = new int[256];
        _players = new VRCPlayerApi[100];
        if (visual != null) { _visualBase = visual.localPosition; _visualScale = visual.localScale; }
        _lastPos = transform.position;
        _lastYaw = transform.eulerAngles.y;
        if (Networking.IsOwner(gameObject))
        {
            state = CONTAINED;
            hp = MaxHp();
            transform.SetPositionAndRotation(homePos, Quaternion.Euler(0f, homeYaw, 0f));
            netPos = homePos;
            netYaw = homeYaw;
        }
        _init = true;
    }

    // ------------------------------------------------------------------ info

    public int MaxHp()
    {
        if (kind == K049) return 4;
        if (kind == K682) return 20;
        if (kind == K939) return 6;
        if (kind == KGEN) return genHp > 1 ? genHp : 1;
        return 1;
    }

    public string Name() { return "SCP-" + scpId; }

    public bool IsBreached() { return state != CONTAINED; }

    public bool IsHostile() { return kind == KGEN ? lethal : (kind != K999 && kind != K131); }

    private bool IsStatue() { return kind == K173 || (kind == KGEN && aiMode == AI_STATUE); }

    private bool ShowsHp() { return kind == K049 || kind == K682 || kind == K939 || (kind == KGEN && reconMode == R_SUBDUE); }

    public int ClassWeight()
    {
        if (objectClass == "Apollyon") return 1;    // rare, thankfully
        if (objectClass == "Keter") return 3;
        if (objectClass == "Euclid") return 2;
        return 1;
    }

    public string StateText()
    {
        if (state == CONTAINED) return "<color=#5fe35f>CONTAINED</color>";
        if (state == STUNNED)
        {
            if (kind == K049) return "<color=#ffd040>BREACHED - SEDATED</color>";
            if (kind == K682) return "<color=#ffd040>BREACHED - INCAPACITATED</color>";
            if (kind == KGEN) return "<color=#ffd040>BREACHED - SUBDUED</color>";
            return "<color=#ffd040>BREACHED - STUNNED</color>";
        }
        if (state == ENRAGED || state == TRIGGERED) return "<color=#ff3030>BREACHED - ENRAGED</color>";
        if (state == LURED) return "<color=#ffd040>BREACHED - LURED</color>";
        if (state == FOLLOWING) return "<color=#ffd040>BREACHED - BEING ESCORTED</color>";
        return "<color=#ff3030>BREACHED</color>";
    }

    // ------------------------------------------------------------------ breach / recontain (any player may call)

    private void TakeOwner()
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
    }

    public void Breach()
    {
        if (state != CONTAINED) return;
        TakeOwner();
        state = BREACHED;
        roused = false;
        hp = MaxHp();
        restraint = 0;
        targetId = -1;
        _hasGoal = false;
        _stateEnd = 0f;
        OpenCell();
        if (voice != null) voice.Play();
        if (facility != null)
            facility.Announce("<color=#ff3030>CONTAINMENT BREACH</color>: " + Name() + " (" + objectClass + ") has breached containment in the " + ZoneText() + ".");
    }

    public void AdminBreach() { Breach(); }

    public void Recontain(string how)
    {
        TakeOwner();
        state = CONTAINED;
        roused = false;
        hp = MaxHp();
        restraint = 0;
        targetId = -1;
        observed = false;
        _hasGoal = false;
        transform.SetPositionAndRotation(homePos, Quaternion.Euler(0f, homeYaw, 0f));
        netPos = homePos;
        netYaw = homeYaw;
        if (cellDoors != null)
            for (int i = 0; i < cellDoors.Length; i++)
                if (cellDoors[i] != null) cellDoors[i].SetOpen(false);
        if (facility != null && how != "")
            facility.Announce("<color=#5fe35f>RECONTAINED</color>: " + Name() + " " + how + ".");
    }

    public void AdminRecontain() { if (state != CONTAINED) Recontain(""); }

    private void OpenCell()
    {
        if (cellDoors == null) return;
        for (int i = 0; i < cellDoors.Length; i++)
            if (cellDoors[i] != null) cellDoors[i].SetOpen(true);
    }

    private string ZoneText()
    {
        if (homeZone == "HCZ") return "Heavy Containment Zone";
        if (homeZone == "SHCZ") return "Super Heavy Containment Zone";
        if (homeZone == "UHCZ") return "Ultra Heavy Containment Zone";
        if (homeZone == "LCZ") return "Light Containment Zone";
        if (homeZone == "EZ") return "Entrance Zone";
        return homeZone;
    }

    private string Who()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        return lp != null ? "by " + lp.displayName : "";
    }

    private SCPPlayer Me() { return facility != null ? facility.player : null; }

    private void Tell(string msg)
    {
        SCPPlayer p = Me();
        if (p != null) p.Show(msg);
    }

    // ------------------------------------------------------------------ recontainment procedures

    public override void Interact()
    {
        SCPPlayer p = Me();
        if (state == CONTAINED) { Tell("<b>" + Name() + "</b> (" + objectClass + ") - " + title + "\nContained."); return; }
        switch (kind)
        {
            case K173:
                TakeOwner();
                observed = ComputeObserved();
                if (!observed) { Tell("Nobody is looking at it!"); return; }
                restraint++;
                if (restraint >= 5) Recontain("was restrained and carried back to its cell " + Who());
                else Tell("Restraining SCP-173... <b>" + restraint + " / 5</b>\nKeep your eyes on it!");
                return;
            case K096:
                if (state == ENRAGED || state == TRIGGERED) { Tell("<color=#ff3030>It's far too dangerous right now.</color>"); return; }
                if (p == null || p.HeldItem("bag") == null) { Tell("You need the <b>Head Bag</b> from SCP-096 Observation (or Containment Engineering)."); return; }
                Recontain("was bagged and walked back to its cell " + Who());
                return;
            case K049:
                if (state != STUNNED) { Tell("Sedate it first: hit it <b>" + hp + "</b> more times with a stun gun."); return; }
                Recontain("was escorted back to its cell while sedated, " + Who());
                return;
            case K999:
                if (p == null || p.HeldItem("candy") == null) { Tell("SCP-999 jiggles happily. Hold a piece of <b>candy</b> (SCP-999 Observation) and press it."); return; }
                TakeOwner();
                state = FOLLOWING;
                targetId = Networking.LocalPlayer.playerId;
                Tell("SCP-999 wants the candy! It follows you. Walk it back into its cell.");
                return;
            case K131:
                TakeOwner();
                state = FOLLOWING;
                targetId = Networking.LocalPlayer.playerId;
                Tell("SCP-131 blinks at you and follows you. Walk it back into its cell.");
                return;
            case K106:
                Tell("Stun guns do nothing to SCP-106.\nGo to <b>SCP-106 Observation</b> (HCZ) and press <b>Broadcast Lure</b>, then <b>Seal Containment</b>.");
                return;
            case K682:
                Tell("SCP-682: " + StateText() + "  Health " + hp + "/20\nWear it down with stun guns, then press <b>Acid Vat Recall</b> in SCP-682 Observation.");
                return;
            case K939:
                Tell("SCP-939 hunts by sound. Lure it into its cell with a <b>Sound Decoy</b>, then press <b>Seal Cell</b> in SCP-939 Observation.");
                return;
            case KGEN:
                GenericInteract();
                return;
        }
    }

    private string WeaponName(string w) { return w == "extinguisher" ? "a fire extinguisher" : "a stun gun"; }

    private void GenericInteract()
    {
        switch (reconMode)
        {
            case R_NONE:
                Tell("<b>" + Name() + "</b> is <color=#ff3030>Apollyon</color> class: it cannot be contained by hand.\nUse a Thaumiel SCP in the Ultra Heavy Containment Zone: <b>SCP-1968</b> rewrites history to undo its breach, <b>SCP-2000</b> resets the whole site.");
                return;
            case R_SUBDUE:
                if (state != STUNNED) { Tell("Subdue it first: hit it <b>" + hp + "</b> more times with " + WeaponName(weapon) + "."); return; }
                Recontain("was subdued and escorted back to its cell " + Who());
                return;
            case R_FOLLOW:
                TakeOwner();
                state = FOLLOWING;
                targetId = Networking.LocalPlayer.playerId;
                Tell(followText != "" ? followText : Name() + " follows you. Walk it back into its cell.");
                return;
            case R_RESTRAIN:
                TakeOwner();
                observed = ComputeObserved();
                if (!observed) { Tell("Nobody is looking at it!"); return; }
                restraint++;
                if (restraint >= 3) Recontain("was restrained and carried back to its cell " + Who());
                else Tell("Restraining " + Name() + "... <b>" + restraint + " / 3</b>\nKeep your eyes on it!");
                return;
            case R_CATCH:
                Recontain("was caught and carried back to its cell " + Who());
                return;
        }
    }

    /// <summary>A stun-gun hit by the local player.</summary>
    public void ShotBy(SCPPlayer p) { ShotWith(p, "stungun"); }

    /// <summary>A bullet hit (hits = how hard the gun hits). Guns wear down the same SCPs a stun gun does.</summary>
    public void ShotByGun(SCPPlayer p, int hits)
    {
        if (state == CONTAINED) return;
        bool works = (kind == KGEN && reconMode == R_SUBDUE && weapon == "stungun") || kind == K049 || kind == K682 || kind == K939;
        if (!works)
        {
            if (kind == K106) Tell("The bullets pass through SCP-106 and leave black stains behind.");
            else if (kind == KGEN && weapon == "extinguisher") Tell("The bullets melt in " + Name() + "'s flames. Use a fire extinguisher.");
            else Tell("Bullets have no effect on " + Name() + ".");
            return;
        }
        if (state == STUNNED) { Tell(Name() + " is already down."); return; }
        if (hits >= 1) SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetHit");
        if (hits >= 2) SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetHit");
        if (hits >= 3) SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetHit");
        int left = hp - hits;
        if (left < 0) left = 0;
        Tell(left > 0 ? "Hit! " + Name() + " " + left + " left" : Name() + " is down!" + (kind == K682 ? " Press <b>Acid Vat Recall</b>." : (kind == K939 ? "" : " Press <b>Escort</b> on it.")));
    }

    /// <summary>A hit from a stun gun or fire extinguisher, fired by the local player.</summary>
    public void ShotWith(SCPPlayer p, string w)
    {
        if (state == CONTAINED) return;
        if (kind == KGEN)
        {
            if (reconMode != R_SUBDUE) { Tell("No effect on " + Name() + "."); return; }
            if (w != weapon) { Tell("That does nothing to " + Name() + ". Use " + WeaponName(weapon) + "."); return; }
            if (state == STUNNED) { Tell(Name() + " is already subdued. Press <b>Escort</b> on it."); return; }
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetHit");
            int gl = hp - 1;
            Tell(gl > 0 ? "Hit! " + Name() + " " + (MaxHp() - gl) + " / " + MaxHp() : Name() + " is subdued! Press <b>Escort</b> on it.");
            return;
        }
        if (w != "stungun") { Tell("That does nothing to " + Name() + "."); return; }
        if (kind == K106) { Tell("The shot passes through SCP-106. No effect."); return; }
        if (kind == K173 || kind == K096 || kind == K999 || kind == K131) { Tell("No effect on " + Name() + "."); return; }
        if (state == STUNNED) { Tell(Name() + " is already down."); return; }
        SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetHit");
        int left = hp - 1;
        if (kind == K049) Tell(left > 0 ? "Hit! SCP-049 sedation " + (4 - left) + " / 4" : "SCP-049 is sedated! Press <b>Escort</b> on it.");
        else if (kind == K682) Tell(left > 0 ? "Hit! SCP-682 health " + left + " / 20" : "SCP-682 is down! Press <b>Acid Vat Recall</b> in its observation room.");
        else if (kind == K939) Tell(left > 0 ? "Hit! SCP-939 " + left + " / 6" : "SCP-939 is stunned for a few seconds.");
    }

    public void NetHit()
    {
        if (state == CONTAINED || state == STUNNED) return;
        if (kind != K049 && kind != K682 && kind != K939 && !(kind == KGEN && reconMode == R_SUBDUE)) return;
        hp--;
        if (hp <= 0)
        {
            hp = 0;
            state = STUNNED;
            _stateEnd = Time.time + (kind == K049 || kind == KGEN ? 30f : (kind == K682 ? 40f : 8f));
            _hasGoal = false;
        }
    }

    /// <summary>The 096 target / 049 victim reports in.</summary>
    public void NetTargetDown()
    {
        if (kind == K096 && (state == ENRAGED || state == TRIGGERED)) { state = BREACHED; targetId = -1; _hasGoal = false; }
    }

    public void NetTouched() { _stateEnd = Time.time + 4f; }

    // consoles
    public void Lure()
    {
        if (kind != K106) return;
        if (state == CONTAINED) { Tell("SCP-106 is contained."); return; }
        TakeOwner();
        state = LURED;
        _stateEnd = 0f;
        _hasGoal = false;
        if (facility != null) facility.Announce("Lure procedure broadcast for SCP-106 " + Who() + ". Seal containment once it is in its cell!");
    }

    public void Seal()
    {
        if (kind != K106) return;
        if (state == CONTAINED) { Tell("SCP-106 is already contained."); return; }
        if (!InCell(transform.position)) { Tell("SCP-106 is not in its cell. " + (state == LURED ? "It's coming..." : "Broadcast the lure first.")); return; }
        Recontain("was sealed in its cell " + Who());
    }

    public void AcidRecall()
    {
        if (kind != K682) return;
        if (state == CONTAINED) { Tell("SCP-682 is contained."); return; }
        if (state != STUNNED) { Tell("SCP-682 must be incapacitated first (health " + hp + "/20). Use stun guns."); return; }
        Recontain("was dragged back into the acid vat " + Who());
    }

    public void SealCell()
    {
        if (kind != K939) return;
        if (state == CONTAINED) { Tell("SCP-939 is contained."); return; }
        if (!InCell(transform.position)) { Tell("SCP-939 is not inside its cell. Lure it in with a sound decoy."); return; }
        Recontain("was sealed in its cell " + Who());
    }

    public bool InCell(Vector3 p)
    {
        return p.x > cellMin.x && p.x < cellMax.x && p.z > cellMin.z && p.z < cellMax.z;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        if (!_init) return;
        if (fx != null && _fxOn == (state == STUNNED))
        {
            _fxOn = state != STUNNED;
            if (_fxOn) fx.Play(); else fx.Stop();
        }
        if (Networking.IsOwner(gameObject))
        {
            OwnerTick();
            netPos = transform.position;
            netYaw = transform.eulerAngles.y;
        }
        else
        {
            if (IsStatue() || (netPos - transform.position).sqrMagnitude > 64f)
                transform.SetPositionAndRotation(netPos, Quaternion.Euler(0f, netYaw, 0f));      // SCP-173 snaps, it never glides
            else
            {
                float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, netPos, k);
                transform.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(transform.eulerAngles.y, netYaw, k), 0f);
            }
        }
        LocalChecks();
        Animate();
        if (Time.time > _nextLabel || _shownState != state)
        {
            _nextLabel = Time.time + 1f;
            _shownState = state;
            UpdateLabels();
        }
    }

    private void UpdateLabels()
    {
        if (statusLabels == null) return;
        string t = "<b>" + Name() + "</b>  <size=70%>" + objectClass + "</size>\n" + StateText();
        if (state != CONTAINED && ShowsHp() && state != STUNNED)
            t += "\n<size=70%>" + hp + " / " + MaxHp() + "</size>";
        if (kind == K173 && state != CONTAINED) t += "\n<size=70%>restraint " + restraint + " / 5</size>";
        if (kind == KGEN && reconMode == R_RESTRAIN && state != CONTAINED) t += "\n<size=70%>restraint " + restraint + " / 3</size>";
        for (int i = 0; i < statusLabels.Length; i++)
            if (statusLabels[i] != null) statusLabels[i].text = t;
    }

    /// <summary>Each player checks whether this SCP has got *them*.</summary>
    private void LocalChecks()
    {
        SCPPlayer p = Me();
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (p == null || lp == null || !p.CanBeHurt()) return;
        Vector3 me = lp.GetPosition();
        int st = state;
        if (state == CONTAINED)
        {
            // still in containment, but it's just as dangerous to anyone who walks into its cell
            if (!InCell(me)) return;
            st = BREACHED;
        }
        Vector3 d = me - transform.position;
        d.y = 0f;
        float dist = d.magnitude;
        if (Mathf.Abs(me.y - transform.position.y) > 2.5f) return;
        switch (kind)
        {
            case K173:
                if (st == BREACHED && !observed && dist < 1.3f) p.Die("SCP-173 (neck snapped)");
                break;
            case K096:
                if (st == ENRAGED && targetId == lp.playerId && dist < 1.6f)
                {
                    p.Die("SCP-096");
                    SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetTargetDown");
                }
                break;
            case K049:
                if (st == BREACHED && dist < 1.3f && Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 8f;
                    p.Infect();
                    SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetTouched");
                }
                break;
            case K106:
                if ((st == BREACHED) && dist < 1.3f) p.SendToPocket();
                break;
            case K682:
                if (st == BREACHED && dist < 2.4f) p.Die("SCP-682");
                break;
            case K939:
                if (st == BREACHED && dist < 1.6f) p.Die("SCP-939");
                break;
            case KGEN:
                if (st != BREACHED || (aiMode == AI_STATUE && observed) || dist >= touchRange) break;
                if (lethal && infects) p.InfectWith(Name(), touchText != "" ? touchText : Name() + " touched you. You're infected.");
                else if (lethal) p.Die(deathCause != "" ? deathCause : Name());
                else if (touchText != "" && Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 12f;
                    p.ShowFor(touchText, 5f);
                }
                break;
            case K999:
                if (dist < 1.5f && Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 15f;
                    p.Show("SCP-999 hugs you. You can't stop laughing!\n<size=70%>(You feel happier.)</size>");
                }
                break;
        }
    }

    /// <summary>
    /// The models are single static meshes, so the motion is procedural: a gait (bob, sway, weight
    /// shift, forward lean) driven by how fast the SCP really moves, leaning into turns, idle
    /// breathing and looking around, and smooth changes of posture (crouching, falling when subdued).
    /// </summary>
    private void Animate()
    {
        if (visual == null) return;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        _animT += dt;
        Vector3 here = transform.position;
        Vector3 d = here - _lastPos;
        d.y = 0f;
        _lastPos = here;
        float v = d.magnitude / dt;
        if (v > 20f) v = 0f;                                         // a teleport, not a step
        _vel = Mathf.Lerp(_vel, v, 1f - Mathf.Exp(-8f * dt));
        float yaw = transform.eulerAngles.y;
        float yr = Mathf.Clamp(Mathf.DeltaAngle(_lastYaw, yaw) / dt, -400f, 400f);
        _lastYaw = yaw;
        _yawRate = Mathf.Lerp(_yawRate, yr, 1f - Mathf.Exp(-6f * dt));

        if (IsStatue()) { visual.localPosition = _visualBase; visual.localRotation = Quaternion.identity; return; }   // never seen moving

        bool quad = kind == K939 || kind == K682;
        bool stunned = state == STUNNED;
        float gait = stunned ? 0f : Mathf.Clamp01(_vel / 2.2f);
        float stride = quad ? 1.3f : 0.85f;                          // metres per step
        _phase += _vel / stride * Mathf.PI * dt;
        float idle = 1f - gait;

        // posture: where the body settles (smoothed, so changes never snap)
        Vector3 postPos = Vector3.zero, postRot = Vector3.zero;
        if (stunned) postRot = new Vector3(0f, 0f, 70f * (kind == K682 ? 0.4f : 1f));
        else if (kind == K096 && state == CONTAINED) { postPos.y = -0.6f; postRot.x = 25f; }   // crouched in the corner
        else if (kind == K106 && state == CONTAINED && !roused) postPos.y = -1.7f;            // sunk into the floor
        float k = 1f - Mathf.Exp(-5f * dt);
        _postPos = Vector3.Lerp(_postPos, postPos, k);
        _postRot = Vector3.Lerp(_postRot, postRot, k);

        // gait and idle on top
        float s1 = Mathf.Sin(_phase);
        Vector3 pos = _visualBase + _postPos;
        Vector3 rot = _postRot;
        if (!stunned)
        {
            pos.y += Mathf.Abs(s1) * (quad ? 0.05f : 0.07f) * gait;                    // step bob
            pos.x += s1 * (quad ? 0.01f : 0.025f) * gait;                              // weight shift
            rot.z += s1 * (quad ? 1.5f : 4.5f) * gait;                                 // sway
            rot.z -= Mathf.Clamp(_yawRate * 0.04f, -12f, 12f) * gait;                  // lean into turns
            rot.x += Mathf.Min(_vel * 2.5f, 14f);                                      // lean forward with speed
            if (quad) rot.x += Mathf.Sin(_phase * 2f) * 2.5f * gait;                   // rocking lope
            rot.y += (Mathf.Sin(_animT * 0.37f) * 9f + Mathf.Sin(_animT * 1.13f) * 3f) * idle;   // looking around
            rot.x += Mathf.Sin(_animT * 0.5f) * 1.5f * idle;
        }
        Vector3 scale = _visualScale;
        float breathe = 1f + Mathf.Sin(_animT * 1.8f) * 0.015f * (stunned ? 0.5f : idle);
        scale.y *= breathe;

        switch (kind)
        {
            case K096:
                if (state == TRIGGERED) pos += new Vector3(Mathf.Sin(_animT * 61f), 0f, Mathf.Cos(_animT * 53f)) * 0.04f;   // screaming fit
                break;
            case K106:
                pos.y += Mathf.Sin(_animT * 2f) * 0.03f;
                rot.z += Mathf.Sin(_animT * 0.9f) * 3f;                                // a slow, wrong lurch
                break;
            case K999:
                float sq = 1f + Mathf.Sin(_animT * 3f + _phase) * 0.08f;               // jelly wobble
                scale = new Vector3(_visualScale.x * sq, _visualScale.y * (2f - sq), _visualScale.z * sq);
                break;
            case K131:
                pos.y += Mathf.Abs(Mathf.Sin(_animT * 7f)) * 0.12f;
                break;
        }
        visual.localPosition = pos;
        visual.localRotation = Quaternion.Euler(rot);
        visual.localScale = scale;
    }

    // ------------------------------------------------------------------ owner simulation

    private void OwnerTick()
    {
        if (state == CONTAINED)
        {
            if (kind == K096)
            {
                if (Time.time > _nextThink)
                {
                    _nextThink = Time.time + 0.25f;
                    int viewer = FindFaceViewer(12f);
                    if (viewer >= 0) { Breach(); Trigger(viewer); }
                }
                return;
            }
            if (Time.time > _nextThink)
            {
                _nextThink = Time.time + 0.2f;
                ThinkCell();
            }
            Move();
            KeepInCell();
            return;
        }
        if (_stateEnd == 0f && (state == STUNNED || state == TRIGGERED)) _stateEnd = Time.time + 10f;   // inherited without a timer

        if (Time.time > _nextThink)
        {
            _nextThink = Time.time + 0.2f;
            Think();
        }
        if (Time.time > _nextDoorCheck && kind != K106)
        {
            _nextDoorCheck = Time.time + 0.5f;
            if (facility != null) facility.OpenDoorsNear(transform.position, 2.2f);
        }
        Move();
    }

    // ------------------------------------------------------------------ life inside the cell

    /// <summary>A contained SCP paces its cell, and goes for anyone who walks in.</summary>
    private void ThinkCell()
    {
        _playerCount = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi.GetPlayers(_players);
        _speed = 0f;
        _direct = true;
        if (IsStatue())
        {
            observed = ComputeObserved();
            if (restraint > 0 && !observed) restraint = 0;
            if (observed) return;
        }
        Vector3 pos = transform.position;
        VRCPlayerApi t = CellIntruder();
        roused = t != null;
        if (t != null)
        {
            Vector3 tp = t.GetPosition();
            if (kind == KGEN && aiMode == AI_FLEE)
            {
                // back into the far corner
                Vector3 c = new Vector3(tp.x < (cellMin.x + cellMax.x) / 2f ? cellMax.x : cellMin.x, 0f,
                                        tp.z < (cellMin.z + cellMax.z) / 2f ? cellMax.z : cellMin.z);
                SetGoal(c, false);
                _speed = chaseSpeed;
                return;
            }
            bool keepsDistance = !IsHostile() && kind != K049;
            if (keepsDistance && Flat(tp - pos) < 1.2f) return;
            SetGoal(tp, false);
            _speed = CellChaseSpeed();
            return;
        }
        if (_hasGoal && !_goalIsWander) { _hasGoal = false; _nextPace = Time.time + Random.Range(1f, 3f); }   // they left: give up
        if (IsStatue()) return;                       // statues only move toward someone
        if (kind == K106) return;                     // sunk into the floor until someone comes in
        // nobody here: pace, stop, look around, pace again
        if (_hasGoal) { _speed = PaceSpeed(); return; }
        if (Time.time < _nextPace) return;
        _nextPace = Time.time + Random.Range(2f, 6f);
        Vector3 g = new Vector3(Random.Range(cellMin.x + 0.8f, cellMax.x - 0.8f), 0f, Random.Range(cellMin.z + 0.8f, cellMax.z - 0.8f));
        SetGoal(g, true);
        _pathLen = 0;
        _speed = PaceSpeed();
    }

    private VRCPlayerApi CellIntruder()
    {
        VRCPlayerApi best = null;
        float bestD = 1e9f;
        for (int i = 0; i < _playerCount && i < _players.Length; i++)
        {
            VRCPlayerApi pl = _players[i];
            if (pl == null || !pl.IsValid() || Hidden(pl)) continue;
            Vector3 pp = pl.GetPosition();
            if (!InCell(pp) || Mathf.Abs(pp.y - transform.position.y) > 3f) continue;
            float d = Flat(pp - transform.position);
            if (d < bestD) { bestD = d; best = pl; }
        }
        return best;
    }

    private float CellChaseSpeed()
    {
        switch (kind)
        {
            case K173: return 12f;
            case K049: return 3.1f;
            case K106: return 1.7f;
            case K682: return 3.7f;
            case K939: return 4.2f;
            case K999: return 1.6f;
            case K131: return 2.6f;
        }
        return Mathf.Max(chaseSpeed, 1f);
    }

    private float PaceSpeed()
    {
        if (kind == KGEN) return Mathf.Clamp(wanderSpeed * 0.8f, 0.6f, 1.6f);
        if (kind == K131 || kind == K939) return 1.4f;
        return 1.0f;
    }

    private void KeepInCell()
    {
        Vector3 p = transform.position;
        float x = Mathf.Clamp(p.x, Mathf.Min(cellMin.x + 0.3f, homePos.x), Mathf.Max(cellMax.x - 0.3f, homePos.x));
        float z = Mathf.Clamp(p.z, Mathf.Min(cellMin.z + 0.3f, homePos.z), Mathf.Max(cellMax.z - 0.3f, homePos.z));
        if (x != p.x || z != p.z) transform.position = new Vector3(x, p.y, z);
    }

    private void Trigger(int playerId)
    {
        state = TRIGGERED;
        targetId = playerId;
        _stateEnd = Time.time + 4f;
        _hasGoal = false;
        if (voice != null) voice.Play();
        if (facility != null)
        {
            VRCPlayerApi t = VRCPlayerApi.GetPlayerById(playerId);
            facility.Announce("<color=#ff3030>SCP-096 has been triggered</color>" + (t != null ? " by " + t.displayName : "") + ". Do not look at its face.");
        }
    }

    private float _speed;
    private bool _direct;

    private void Think()
    {
        _playerCount = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi.GetPlayers(_players);
        _speed = 0f;
        _direct = false;
        Vector3 pos = transform.position;

        switch (kind)
        {
            case K173:
            {
                observed = ComputeObserved();
                if (restraint > 0 && !observed) restraint = 0;
                if (observed) return;
                VRCPlayerApi t = NearestPlayer(35f, false);
                if (t != null) SetGoal(t.GetPosition(), false); else Wander();
                _speed = 12f;
                return;
            }
            case K096:
            {
                if (state == TRIGGERED)
                {
                    if (Time.time > _stateEnd) { state = ENRAGED; _stateEnd = Time.time + 90f; }
                    return;
                }
                if (state == ENRAGED)
                {
                    VRCPlayerApi t = VRCPlayerApi.GetPlayerById(targetId);
                    if (t == null || !t.IsValid() || Time.time > _stateEnd || InPocket(t.GetPosition())) { state = BREACHED; targetId = -1; return; }
                    SetGoal(t.GetPosition(), false);
                    _speed = 7.5f;
                    return;
                }
                int viewer = FindFaceViewer(25f);
                if (viewer >= 0) { Trigger(viewer); return; }
                Wander();
                _speed = 0.9f;
                return;
            }
            case K049:
            {
                if (state == STUNNED) { if (Time.time > _stateEnd) { state = BREACHED; hp = MaxHp(); } return; }
                if (Time.time < _stateEnd) return;   // just touched someone
                VRCPlayerApi t = NearestPlayer(16f, true);
                if (t != null) { SetGoal(t.GetPosition(), false); _speed = 3.1f; }
                else { Wander(); _speed = 1.5f; }
                return;
            }
            case K106:
            {
                _direct = true;
                if (state == LURED)
                {
                    SetGoal(homePos, false);
                    _speed = 3.2f;
                    if (InCell(pos))
                    {
                        if (_stateEnd == 0f) _stateEnd = Time.time + 40f;
                        else if (Time.time > _stateEnd) { state = BREACHED; _stateEnd = 0f; if (facility != null) facility.Announce("SCP-106 left its cell again. Lure it back and seal containment in time."); }
                    }
                    return;
                }
                VRCPlayerApi t = NearestPlayer(45f, false);
                if (t != null) { SetGoal(t.GetPosition(), false); _speed = 1.7f; }
                else { Wander(); _speed = 1.2f; }
                return;
            }
            case K682:
            {
                if (state == STUNNED) { if (Time.time > _stateEnd) { state = BREACHED; hp = 10; if (facility != null) facility.Announce("SCP-682 is back on its feet!"); } return; }
                if (Time.time > _regen) { _regen = Time.time + 3f; if (hp < 20) hp++; }
                VRCPlayerApi t = NearestPlayer(22f, true);
                if (t != null) { SetGoal(t.GetPosition(), false); _speed = 3.7f; }
                else { Wander(); _speed = 1.8f; }
                return;
            }
            case K939:
            {
                if (state == STUNNED) { if (Time.time > _stateEnd) { state = BREACHED; hp = MaxHp(); } return; }
                SCPItem d = facility != null ? facility.LoudestDecoy(pos, 45f) : null;
                if (d != null) { SetGoal(d.transform.position, false); _speed = 3.2f; return; }
                VRCPlayerApi t = NoisyPlayer(26f);
                if (t != null) { SetGoal(t.GetPosition(), false); _speed = 4.2f; }
                else { Wander(); _speed = 1.4f; }
                return;
            }
            case K999:
            case K131:
            {
                bool is999 = kind == K999;
                if (state == FOLLOWING)
                {
                    if (InCell(pos)) { Recontain(is999 ? "followed the candy back into its cell" : "followed its escort back into its cell"); return; }
                    VRCPlayerApi f = VRCPlayerApi.GetPlayerById(targetId);
                    if (f == null || !f.IsValid()) { state = BREACHED; targetId = -1; return; }
                    Vector3 fp = f.GetPosition();
                    if (Flat(fp - pos) > 1.8f) { SetGoal(fp, false); _speed = is999 ? 2.6f : 3.0f; }
                    return;
                }
                VRCPlayerApi t = NearestPlayer(is999 ? 10f : 9f, true);
                if (t != null && Flat(t.GetPosition() - pos) > (is999 ? 1.2f : 2.5f)) { SetGoal(t.GetPosition(), false); _speed = is999 ? 1.6f : 2.6f; }
                else if (t == null) { Wander(); _speed = is999 ? 1.1f : 2.0f; }
                return;
            }
            case KGEN:
                ThinkGeneric(pos);
                return;
        }
    }

    private float _nextFlee;

    private void ThinkGeneric(Vector3 pos)
    {
        if (state == STUNNED)
        {
            if (Time.time > _stateEnd) { state = BREACHED; hp = regenerates ? Mathf.Max(1, MaxHp() / 2) : MaxHp(); }
            return;
        }
        if (regenerates && Time.time > _regen) { _regen = Time.time + 3f; if (hp < MaxHp()) hp++; }
        if (state == FOLLOWING)
        {
            if (InCell(pos)) { Recontain("followed its escort back into its cell"); return; }
            VRCPlayerApi f = VRCPlayerApi.GetPlayerById(targetId);
            if (f == null || !f.IsValid()) { state = BREACHED; targetId = -1; return; }
            Vector3 fp = f.GetPosition();
            if (Flat(fp - pos) > 1.8f) { SetGoal(fp, false); _speed = Mathf.Max(chaseSpeed, 2.4f); }
            return;
        }
        switch (aiMode)
        {
            case AI_STATUE:
            {
                observed = ComputeObserved();
                if (restraint > 0 && !observed) restraint = 0;
                if (observed) return;
                if (appearsBehind && TryAppearBehind()) return;
                VRCPlayerApi t = NearestPlayer(senseRange, false);
                if (t != null) SetGoal(t.GetPosition(), false); else Wander();
                _speed = chaseSpeed;
                return;
            }
            case AI_FRIEND:
            {
                VRCPlayerApi t = NearestPlayer(senseRange, true);
                if (t != null) { if (Flat(t.GetPosition() - pos) > 1.0f) { SetGoal(t.GetPosition(), false); _speed = chaseSpeed; } }
                else { Wander(); _speed = wanderSpeed; }
                return;
            }
            case AI_FLEE:
            {
                VRCPlayerApi t = NearestPlayer(senseRange, true);
                if (t == null) { Wander(); _speed = wanderSpeed; return; }
                _speed = chaseSpeed;
                if (Time.time < _nextFlee && _hasGoal) return;
                _nextFlee = Time.time + 1.5f;
                // run to the spot that puts the most distance between it and the player
                Vector3 threat = t.GetPosition();
                Vector3 best = pos;
                float bestScore = -1e9f;
                for (int i = 0; i < 10 && nav != null; i++)
                {
                    int n = nav.RandomNode(homeZone);
                    if (n < 0) break;
                    Vector3 np = nav.NodePos(n);
                    float score = Flat(np - threat) - 0.5f * Flat(np - pos);
                    if (Flat(np - threat) < Flat(np - pos)) score -= 20f;     // that way is past the player
                    if (score > bestScore) { bestScore = score; best = np; }
                }
                SetGoal(best, false);
                return;
            }
            default:
            {
                if (lethal && Time.time < _stateEnd) return;
                VRCPlayerApi t = NearestPlayer(senseRange, needsSight);
                if (t != null) { SetGoal(t.GetPosition(), false); _speed = chaseSpeed; }
                else { Wander(); _speed = wanderSpeed; }
                return;
            }
        }
    }

    /// <summary>SCP-650's trick: while nobody watches it, it is suddenly standing right behind a random player.</summary>
    private bool TryAppearBehind()
    {
        if (_nextBehind == 0f) _nextBehind = Time.time + Random.Range(25f, 50f);
        if (Time.time < _nextBehind) return false;
        _nextBehind = Time.time + Random.Range(45f, 90f);
        if (_players == null || _playerCount <= 0) return false;
        int start = Random.Range(0, _playerCount);
        for (int k = 0; k < _playerCount && k < _players.Length; k++)
        {
            VRCPlayerApi pl = _players[(start + k) % _playerCount];
            if (pl == null || !pl.IsValid() || Hidden(pl)) continue;
            Vector3 feet = pl.GetPosition();
            if (InPocket(feet)) continue;
            VRCPlayerApi.TrackingData head = pl.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 fwd = head.rotation * Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) continue;
            fwd.Normalize();
            Vector3 spot = feet - fwd * 1.1f;
            Vector3 chest = feet + Vector3.up * 1.2f;
            if (!LineClear(chest, spot + Vector3.up * 1.2f)) continue;              // a wall right behind them
            if (!Physics.Raycast(spot + Vector3.up * 1.2f, Vector3.down, 2.0f, LOS_MASK, QueryTriggerInteraction.Ignore)) continue;   // no floor there
            transform.SetPositionAndRotation(spot, Quaternion.LookRotation(fwd));
            _hasGoal = false;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ senses

    private bool InPocket(Vector3 p) { return p.x > 200f; }

    private float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    private bool LineClear(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return true;
        return !Physics.Raycast(a, d / len, len, LOS_MASK, QueryTriggerInteraction.Ignore);
    }

    /// <summary>SCP-268: whoever holds the Cap of Neglect goes unnoticed.</summary>
    private bool Hidden(VRCPlayerApi pl)
    {
        if (facility == null || facility.cap == null) return false;
        VRC_Pickup pk = (VRC_Pickup)facility.cap.GetComponent(typeof(VRC_Pickup));
        return pk != null && pk.IsHeld && pk.currentPlayer == pl;
    }

    private VRCPlayerApi NearestPlayer(float range, bool needSight)
    {
        Vector3 eye = transform.position + Vector3.up * 1.4f;
        VRCPlayerApi best = null;
        float bestD = range;
        for (int i = 0; i < _playerCount && i < _players.Length; i++)
        {
            VRCPlayerApi pl = _players[i];
            if (pl == null || !pl.IsValid() || Hidden(pl)) continue;
            Vector3 pp = pl.GetPosition();
            if (InPocket(pp) || Mathf.Abs(pp.y - transform.position.y) > 3f) continue;
            float d = Flat(pp - transform.position);
            if (d >= bestD) continue;
            if (needSight && !LineClear(eye, pp + Vector3.up * 1.4f)) continue;
            best = pl;
            bestD = d;
        }
        return best;
    }

    /// <summary>SCP-939 hears players who run, or anyone very close.</summary>
    private VRCPlayerApi NoisyPlayer(float range)
    {
        VRCPlayerApi best = null;
        float bestD = range;
        for (int i = 0; i < _playerCount && i < _players.Length; i++)
        {
            VRCPlayerApi pl = _players[i];
            if (pl == null || !pl.IsValid() || Hidden(pl)) continue;
            Vector3 pp = pl.GetPosition();
            if (InPocket(pp)) continue;
            float d = Flat(pp - transform.position);
            if (d >= bestD) continue;
            Vector3 v = pl.GetVelocity();
            v.y = 0f;
            if (d > 3f && v.magnitude < 2.6f) continue;
            best = pl;
            bestD = d;
        }
        return best;
    }

    /// <summary>SCP-173: is anyone looking at it (with a clear line of sight)?</summary>
    private bool ComputeObserved()
    {
        if (_players == null) _players = new VRCPlayerApi[100];
        _playerCount = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi.GetPlayers(_players);
        Vector3 target = transform.position + Vector3.up * 1.2f;
        for (int i = 0; i < _playerCount && i < _players.Length; i++)
        {
            VRCPlayerApi pl = _players[i];
            if (pl == null || !pl.IsValid()) continue;
            VRCPlayerApi.TrackingData head = pl.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 to = target - head.position;
            float dist = to.magnitude;
            if (dist > 40f || dist < 0.01f) continue;
            if (Vector3.Angle(head.rotation * Vector3.forward, to) > 55f) continue;
            if (LineClear(head.position, target)) return true;
        }
        return false;
    }

    /// <summary>SCP-096: a player whose eyes are on its face, and whose face it can see. -1 if none.</summary>
    private int FindFaceViewer(float range)
    {
        if (_players == null) _players = new VRCPlayerApi[100];
        _playerCount = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi.GetPlayers(_players);
        Transform f = face != null ? face : transform;
        Vector3 fp = f.position;
        Vector3 fwd = transform.forward;
        for (int i = 0; i < _playerCount && i < _players.Length; i++)
        {
            VRCPlayerApi pl = _players[i];
            if (pl == null || !pl.IsValid() || Hidden(pl)) continue;
            VRCPlayerApi.TrackingData head = pl.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 to = fp - head.position;
            float dist = to.magnitude;
            if (dist > range || dist < 0.01f) continue;
            if (Vector3.Angle(head.rotation * Vector3.forward, to) > 14f) continue;   // looking right at it
            Vector3 back = -to;
            back.y = 0f;
            if (Vector3.Dot(fwd, back.normalized) < 0.35f) continue;                // and in front of its face
            if (LineClear(head.position, fp)) return pl.playerId;
        }
        return -1;
    }

    // ------------------------------------------------------------------ movement

    private void SetGoal(Vector3 g, bool wander)
    {
        g.y = 0f;
        if (_hasGoal && !wander && (g - _goal).sqrMagnitude < 1f && !_goalIsWander) { _goal = g; return; }
        _goal = g;
        _hasGoal = true;
        _goalIsWander = wander;
        _nextRepath = 0f;
    }

    private void Wander()
    {
        if (_hasGoal && _goalIsWander && Flat(_goal - transform.position) > 1f && Time.time < _stuckCheck + 12f) return;
        if (nav == null) return;
        int n = nav.RandomNode(Random.value < 0.75f ? homeZone : "");
        if (n < 0) return;
        SetGoal(nav.NodePos(n), true);
        _stuckCheck = Time.time;
    }

    private void Move()
    {
        if (!_hasGoal || _speed <= 0f) return;
        Vector3 pos = transform.position;
        Vector3 next = _goal;

        if (!_direct && nav != null)
        {
            if (Time.time > _nextRepath)
            {
                _nextRepath = Time.time + 1f;
                _pathIdx = 0;
                _pathLen = 0;
                Vector3 eye = Vector3.up * 1.0f;
                if (Flat(_goal - pos) > 12f || !LineClear(pos + eye, _goal + eye))
                    _pathLen = nav.FindPath(nav.NearestNode(pos), nav.NearestNode(_goal), _path);
            }
            while (_pathIdx < _pathLen && Flat(nav.NodePos(_path[_pathIdx]) - pos) < 0.35f) _pathIdx++;
            if (_pathIdx < _pathLen)
            {
                // skip ahead when the goal itself is already in plain sight
                next = nav.NodePos(_path[_pathIdx]);
                if (_pathIdx == _pathLen - 1 && LineClear(pos + Vector3.up, _goal + Vector3.up)) next = _goal;
            }
        }

        Vector3 to = next - pos;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist < 0.05f)
        {
            if (_goalIsWander && _pathIdx >= _pathLen) _hasGoal = false;
            return;
        }
        Vector3 dir = to / dist;
        if (IsStatue())
        {
            // jumps, so no one ever sees it slide
            if (Time.time < _nextStep) return;
            _nextStep = Time.time + 0.25f;
            float step = Mathf.Min(dist, 3f);
            transform.SetPositionAndRotation(pos + dir * step, Quaternion.LookRotation(dir));
            return;
        }
        float stepLen = Mathf.Min(dist, _speed * Time.deltaTime);
        transform.position = pos + dir * stepLen;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 360f * Time.deltaTime), 0f);
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        _hasGoal = false;
        _nextThink = 0f;
        if (state == STUNNED || state == TRIGGERED || state == LURED) _stateEnd = 0f;
        if (state == ENRAGED) _stateEnd = Time.time + 60f;
    }
}

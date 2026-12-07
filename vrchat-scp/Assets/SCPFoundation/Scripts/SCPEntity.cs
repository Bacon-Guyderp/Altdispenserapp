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
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]   // sent only when something changed (see SendIfChanged)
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
    public Vector3 cellMin, cellMax;        // the cell's floor area (world x/z; y = its floor and ceiling)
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

    // canon behaviours (from each SCP's wiki article)
    public bool retaliates;                 // SCP-053: whoever hurts her dies seconds later
    public bool killReset;                  // SCP-076: only death stops it, and it reforms in its coffin
    public bool freeRoam;                   // SCP-529, 999, 131: harmless; they stay in their cell until someone opens
                                            // its door, then wander the site (no alarm). Walk them home to shut them in again.
    public float lullTime;                  // SCP-247: seems a harmless kitten; kills after this long close by
    public bool lightFlee;                  // SCP-280: a sudden bright light (gunfire) sends it back into its dark cell
    public int touchDamage;                 // SCP-372: a hit that hurts instead of killing
    public float auraDps, auraRange;        // SCP-966 (sleep loss), SCP-1440 (escalating disasters)
    public bool auraGrows;                  // SCP-1440: the longer you stay near, the worse it gets
    public bool invisible;                  // SCP-966: only visible in infrared (you glimpse it up close)
    public bool stare;                      // SCP-1013: eye contact paralyses
    public bool warns;                      // SCP-131: swarms your feet when something dangerous is near
    public bool touchHeals;                 // SCP-999 (and 1048): its hug patches you up
    public bool petrifies;                  // SCP-1120: its touch turns you to stone over 3 minutes, then it lies down dormant;
                                            // stun guns spark off the rock, and it can be herded back into its cell
    [UdonSynced] public bool dormant;       // SCP-1120 lying supine after it got someone (stays down until escorted)
    private bool _leftCell;
    public string[] jokeLines;              // the joke wing: what Indigo does when you pet him, etc.
    private int _jokeLast = -1;
    private float _nextPudding;
    private float _lull, _auraAcc, _auraNear, _nextStare, _nextWarn;
    private Renderer[] _renderers;

    // SCP-939: it calls out in the voices of people it has killed
    public AudioSource mimic;
    public AudioClip[] mimicClips;
    public string[] mimicLines;
    [UdonSynced] public int mimicSeq, mimicIdx;
    [UdonSynced] public string lastVictim = "";
    private int _heardSeq = -1;
    private float _nextMimic;
    private bool _shown = true;

    [UdonSynced] public int state;
    [UdonSynced] public Vector3 netPos;
    [UdonSynced] public float netYaw;
    [UdonSynced] public int targetId = -1;
    [UdonSynced] public bool observed;
    [UdonSynced] public int hp;
    [UdonSynced] public int restraint;
    [UdonSynced] public bool released;      // a free-roamer whose door somebody opened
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
    private const int BODY_MASK = 1 | (1 << 11);   // what a body bumps into: walls, doors and glass (Environment)
    public float bodyRadius = 0.3f;   // set by Build Facility from its collider (kept small enough for doorways)

    void Start()
    {
        _path = new int[256];
        _players = new VRCPlayerApi[100];
        if (visual != null) { _visualBase = visual.localPosition; _visualScale = visual.localScale; }
        if (invisible && visual != null) _renderers = visual.GetComponentsInChildren<Renderer>();
        _lastPos = transform.position;
        _lastYaw = transform.eulerAngles.y;
        if (Networking.IsOwner(gameObject))
        {
            state = CONTAINED;                      // free-roamers too: they wait for someone to let them out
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

    public bool IsBreached() { return state != CONTAINED && !(freeRoam && state != FOLLOWING); }

    public bool IsHostile() { return kind == KGEN ? (lethal || lullTime > 0f || auraDps > 0f || touchDamage > 0) : (kind != K999 && kind != K131); }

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
        if (freeRoam && state == CONTAINED) return "<color=#5fe35f>CONTAINED</color> <size=70%>(harmless: open its door and it will wander out)</size>";
        if (freeRoam && state != FOLLOWING) return "<color=#5fe35f>FREE TO ROAM</color> <size=70%>(let out; harmless)</size>";
        if (state == CONTAINED) return "<color=#5fe35f>CONTAINED</color>";
        if (state == STUNNED)
        {
            if (kind == K049) return "<color=#ffd040>BREACHED - SEDATED</color>";
            if (kind == K682) return "<color=#ffd040>BREACHED - INCAPACITATED</color>";
            if (kind == KGEN && dormant) return "<color=#ffd040>BREACHED - DORMANT</color>";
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
        if (state != CONTAINED || freeRoam) return;
        TakeOwner();
        state = BREACHED;
        roused = false;
        dormant = false;
        _leftCell = false;
        hp = MaxHp();
        restraint = 0;
        targetId = -1;
        _hasGoal = false;
        _stateEnd = 0f;
        OpenCell();
        if (voice != null) voice.Play();
        if (facility != null)
            facility.Announce("<color=#ff3030>CONTAINMENT BREACH</color>: " + Name() + " (" + objectClass + ") has breached containment in the " + ZoneText() + "." +
                (scpId == "173-J" ? " It is wearing a sombrero and shaking castanets: it has entered a fiesta state." :
                 scpId == "682-J" ? " It says it is the bestest and can do anything." :
                 scpId == "049-J" ? " It says it smells pestilence over there." :
                 scpId == "007-J" ? " The muffin has walked off. The cafeteria is under armed guard." : ""));
    }

    public void AdminBreach() { if (freeRoam) { if (state == CONTAINED) Release(); return; } Breach(); }

    /// <summary>A free-roamer's door was opened: it ambles out when it likes. No alarm, it's harmless.</summary>
    private void Release()
    {
        TakeOwner();
        released = true;
        state = BREACHED;
        targetId = -1;
        _hasGoal = false;
        if (facility != null) facility.Announce("<color=#5fe35f>NOTICE</color>: " + Name() + "'s cell was opened in the " + ZoneText() + ". It is harmless and free to roam; walk it back to its cell to shut it in again.");
    }

    private bool CellOpen()
    {
        if (cellDoors == null) return false;
        for (int i = 0; i < cellDoors.Length; i++)
            if (cellDoors[i] != null && cellDoors[i].isOpen) return true;
        return false;
    }

    public void Recontain(string how)
    {
        TakeOwner();
        state = CONTAINED;
        roused = false;
        dormant = false;
        _leftCell = false;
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
        if (freeRoam) { released = false; return; }      // home again: it stays put until someone opens the door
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
                if (state == STUNNED && scpId == "049-J" && Random.value < 0.3f)
                {
                    // it always slips away: this time while the escort argues about 二 versus 两
                    TakeOwner();
                    state = BREACHED;
                    hp = MaxHp();
                    Tell("While the escort argues about whether it's 二 or 两, SCP-049-J slips out a side door. \"Oh look, more pestilence over there!\"");
                    return;
                }
                if (state != STUNNED && petrifies) { Tell("Don't touch it while it's active! Herd it back into its cell, or bring it down with gunfire (<b>" + hp + "</b> more hits on the bone). It also goes dormant after it gets someone."); return; }
                if (state != STUNNED) { Tell("Subdue it first: hit it <b>" + hp + "</b> more times with " + WeaponName(weapon) + "."); return; }
                Recontain("was subdued and escorted back to its cell " + Who());
                return;
            case R_FOLLOW:
                TakeOwner();
                state = FOLLOWING;
                targetId = Networking.LocalPlayer.playerId;
                Tell((JokeLine() != "" ? JokeLine() + "\n" : "") + (followText != "" ? followText : Name() + " follows you. Walk it back into its cell."));
                return;
            case R_RESTRAIN:
                TakeOwner();
                observed = ComputeObserved();
                if (!observed) { Tell("Nobody is looking at it!"); return; }
                restraint++;
                if (scpId == "173-J")
                {
                    // the original procedure: a friendly pat
                    if (restraint >= 3) Recontain("was given a friendly pat (\"Run along now, you little scamp\") and ran along back to its cell " + Who());
                    else Tell("You pat it. \"Run along now, you little scamp.\" <b>" + restraint + " / 3</b>\nDon't blink! (Closing one eye at a time never works.)");
                    return;
                }
                if (restraint >= 3) Recontain("was restrained and carried back to its cell " + Who());
                else Tell("Restraining " + Name() + "... <b>" + restraint + " / 3</b>\nKeep your eyes on it!");
                return;
            case R_CATCH:
                if (scpId == "007-J") { Recontain("(the muffin) was caught and put back on its plate under armed guard " + Who()); return; }
                Recontain("was caught and carried back to its cell " + Who());
                return;
        }
    }

    /// <summary>A stun-gun hit by the local player.</summary>
    public void ShotBy(SCPPlayer p) { ShotWith(p, "stungun"); }

    /// <summary>A bullet hit (hits = how hard the gun hits). Guns wear down the same SCPs a stun gun does.</summary>
    public void ShotByGun(SCPPlayer p, int hits)
    {
        if (Retaliate(p)) return;
        if (state == CONTAINED) return;
        if (lightFlee) { Recontain("fled the muzzle flash back into its dark cell"); return; }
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
        if (Retaliate(p)) return;
        if (state == CONTAINED) return;
        if (lightFlee && w == "stungun") { Recontain("fled the flash back into its dark cell"); return; }
        if (kind == KGEN)
        {
            if (reconMode != R_SUBDUE) { Tell("No effect on " + Name() + "."); return; }
            if (petrifies && w == "stungun") { Tell("The charge crackles harmlessly over " + Name() + "'s rock crust. Shoot the bone where it shows through."); return; }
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

    /// <summary>A random line from the joke article (no repeats in a row).</summary>
    private string JokeLine()
    {
        if (jokeLines == null || jokeLines.Length == 0) return "";
        int i = Random.Range(0, jokeLines.Length);
        if (i == _jokeLast && jokeLines.Length > 1) i = (i + 1) % jokeLines.Length;
        _jokeLast = i;
        return jokeLines[i];
    }

    /// <summary>SCP-053: attack her and your heart gives out. She heals at once.</summary>
    private bool Retaliate(SCPPlayer p)
    {
        if (!retaliates) return false;
        if (p != null) p.Die(Name() + " (your heart stopped seconds after you hurt her)");
        return true;
    }

    /// <summary>A sudden flash (SCP-978's camera) near an SCP that fears light.</summary>
    public void Flash()
    {
        if (state == CONTAINED || freeRoam) return;
        if (kind == K939 && state == BREACHED)
        {
            // it can't stand bright light: the flash stuns it for a few seconds
            TakeOwner();
            state = STUNNED;
            _stateEnd = Time.time + 6f;
            _hasGoal = false;
            Tell("The flash makes SCP-939 recoil and cower.");
            return;
        }
        if (!lightFlee) return;
        Recontain("fled the camera flash back into its dark cell");
    }

    public bool FearsLight() { return lightFlee || kind == K939; }

    private void PlayMimic()
    {
        if (mimicClips == null || mimicIdx < 0 || mimicIdx >= mimicClips.Length) return;
        if (mimic != null) { mimic.clip = mimicClips[mimicIdx]; mimic.Play(); }
        VRCPlayerApi lp = Networking.LocalPlayer;
        SCPPlayer p = Me();
        if (lp == null || p == null) return;
        if (Vector3.Distance(lp.GetPosition(), transform.position) > 30f) return;
        string line = mimicLines != null && mimicIdx < mimicLines.Length ? mimicLines[mimicIdx] : "Help me...";
        p.ShowFor("<i>\"" + line + "\"</i>\n<size=70%>" + (lastVictim != "" ? "It sounds like <b>" + lastVictim + "</b>." : "It sounds like someone who needs help.") + "</size>", 3.5f);
    }

    /// <summary>SCP-2521: someone wrote its number. It comes for them.</summary>
    public void Summon()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return;
        TakeOwner();
        if (state == CONTAINED) { state = BREACHED; hp = MaxHp(); restraint = 0; roused = false; }
        targetId = lp.playerId;
        AppearBehind(lp, true);
        if (facility != null) facility.Announce("<color=#ff3030>" + Name() + "</color> has appeared. Somebody wrote its number.");
    }

    public void NetHit()
    {
        if (state == CONTAINED || state == STUNNED) return;
        if (kind != K049 && kind != K682 && kind != K939 && !(kind == KGEN && reconMode == R_SUBDUE)) return;
        hp--;
        if (hp <= 0 && killReset)
        {
            Recontain("was killed. Its body crumbles and it begins to reform inside its coffin");
            return;
        }
        if (hp <= 0 && scpId == "682-J" && facility != null)
            facility.Announce("SCP-682-J shatters into pieces! ...The pieces put themselves back together, very small. Lizerd wins. (Escort it to its acid tank while it's tiny.)");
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

    /// <summary>SCP-1120 touched someone: it stops, lies on its back and goes dormant until it's escorted home.</summary>
    public void NetPetrified()
    {
        if (!petrifies || state == CONTAINED) return;
        state = STUNNED;
        dormant = true;
        targetId = -1;
        _hasGoal = false;
        if (facility != null) facility.Announce(Name() + " has gone dormant. Someone is turning to stone. Escort it back to its cell.");
    }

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
        return p.x > cellMin.x && p.x < cellMax.x && p.z > cellMin.z && p.z < cellMax.z && p.y > cellMin.y - 1f && p.y < cellMax.y;
    }

    // ------------------------------------------------------------------ per frame

    private float _nextFarTick;

    void Update()
    {
        if (!_init) return;
        if (fx != null && _fxOn == (state == STUNNED))
        {
            _fxOn = state != STUNNED;
            if (_fxOn) fx.Play(); else fx.Stop();
        }
        // far away and still contained: nobody can see it, so tick it a few times a second and don't animate it
        VRCPlayerApi lpv = Networking.LocalPlayer;
        if (state == CONTAINED && !roused && lpv != null && (lpv.GetPosition() - transform.position).sqrMagnitude > 400f)
        {
            if (Networking.IsOwner(gameObject) && Time.time > _nextFarTick)
            {
                _nextFarTick = Time.time + 0.25f;
                OwnerTick();
                netPos = transform.position;
                netYaw = transform.eulerAngles.y;
                SendIfChanged();
            }
            _lastPos = transform.position;
            _heardSeq = mimicSeq;
            if (Time.time > _nextLabel || _shownState != state)
            {
                _nextLabel = Time.time + 1f;
                _shownState = state;
                UpdateLabels();
            }
            return;
        }
        if (Networking.IsOwner(gameObject))
        {
            OwnerTick();
            netPos = transform.position;
            netYaw = transform.eulerAngles.y;
            SendIfChanged();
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
        UpdateVisibility();
        if (mimicSeq != _heardSeq) { bool skip = _heardSeq < 0; _heardSeq = mimicSeq; if (!skip) PlayMimic(); }
        if (Time.time > _nextLabel || _shownState != state)
        {
            _nextLabel = Time.time + 1f;
            _shownState = state;
            UpdateLabels();
        }
    }

    // ------------------------------------------------------------------ network: only what changed, at most ~7 times a second

    private float _nextSend;
    private Vector3 _sPos;
    private float _sYaw;
    private int _sState = -1, _sTarget, _sHp, _sRestraint, _sMimic;
    private bool _sObserved, _sRoused, _sReleased, _sDormant;
    private string _sVictim = "";

    private void SendIfChanged()
    {
        if (Time.time < _nextSend) return;
        bool moved = (netPos - _sPos).sqrMagnitude > 0.0025f || Mathf.Abs(Mathf.DeltaAngle(netYaw, _sYaw)) > 3f;
        bool changed = state != _sState || targetId != _sTarget || hp != _sHp || restraint != _sRestraint || mimicSeq != _sMimic
                    || observed != _sObserved || roused != _sRoused || released != _sReleased || dormant != _sDormant || lastVictim != _sVictim;
        if (!moved && !changed) return;
        // a change of state goes out at once; plain movement at 7 Hz (others smooth it), slower while still in the cell
        _nextSend = Time.time + (changed ? 0.05f : state == CONTAINED ? 0.4f : 0.14f);
        _sPos = netPos; _sYaw = netYaw; _sState = state; _sTarget = targetId; _sHp = hp; _sRestraint = restraint; _sMimic = mimicSeq;
        _sObserved = observed; _sRoused = roused; _sReleased = released; _sDormant = dormant; _sVictim = lastVictim;
        RequestSerialization();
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
        if (p.role == SCPPlayer.ROLE_SCP && IsHostile()) return;      // one of their own: it leaves you alone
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
        if (scpId == "173-J" && InCell(me) && Time.time > _nextPudding)
        {
            // the floor is a few centimetres of chocolate pudding
            _nextPudding = Time.time + 1f;
            p.StartEffect("slow", 2f);
            if (Time.time > _touchCooldown) p.ShowFor("<color=#a07040>You're wading through chocolate pudding. It's very slippery.</color>", 2f);
        }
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
                if (st == BREACHED && dist < 6f) p.Amnesia(30f);          // AMN-C227 on its breath
                if (st == BREACHED && dist < 1.6f)
                {
                    // it learns your voice
                    Networking.SetOwner(lp, gameObject);
                    lastVictim = lp.displayName;
                    p.Die("SCP-939");
                }
                break;
            case KGEN:
                if (st == BREACHED) CanonChecks(p, lp, me, dist);
                if (st != BREACHED || (aiMode == AI_STATUE && observed) || dist >= touchRange) break;
                if (lullTime > 0f) break;                     // SCP-247 handles its own touch
                if (touchDamage > 0)
                {
                    if (Time.time > _touchCooldown) { _touchCooldown = Time.time + 2.5f; p.Damage(touchDamage, Name()); if (touchText != "") p.ShowFor(touchText, 3f); }
                    break;
                }
                if (lethal && petrifies)
                {
                    if (dormant) break;
                    if (p.Petrify(deathCause != "" ? deathCause : Name(), 180f))
                        SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetPetrified");
                    break;
                }
                if (lethal && infects) p.InfectWith(Name(), touchText != "" ? touchText : Name() + " touched you. You're infected.");
                else if (lethal) p.Die(deathCause != "" ? deathCause : Name());
                else if (touchText != "" && Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 12f;
                    p.ShowFor(touchText, 5f);
                    if (touchHeals) p.HealHp();
                }
                break;
            case K999:
                if (dist < 1.5f && Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 15f;
                    p.HealHp();
                    p.Show("SCP-999 hugs you. You can't stop laughing!\n<size=70%>(You feel happier, and your wounds don't hurt any more.)</size>");
                }
                break;
            case K131:
                if (dist < 4f) WarnOfDanger(p, me);
                break;
        }
    }

    /// <summary>Per-player canon effects of a generic SCP that's loose (or that you walked in on).</summary>
    private void CanonChecks(SCPPlayer p, VRCPlayerApi lp, Vector3 me, float dist)
    {
        float dt = Time.deltaTime;
        // SCP-247: its psychic field says "harmless kitten" while it plays with you... then it kills
        if (lullTime > 0f)
        {
            if (dist < 2.5f)
            {
                bool clear = p.Shielded();                 // SCP-148 blocks the field
                _lull += dt * (clear ? 3f : 1f);
                if (_lull >= lullTime) { _lull = 0f; p.Die(deathCause != "" ? deathCause : Name()); return; }
                if (Time.time > _touchCooldown)
                {
                    _touchCooldown = Time.time + 10f;
                    p.ShowFor(clear ? "<color=#ff6060>Through SCP-148's quiet you see it as it is: a full-grown tiger, sizing you up. Get away from it!</color>"
                                    : (touchText != "" ? touchText : Name() + " purrs.") + "\n<size=70%>It's so sweet. Surely it's harmless.</size>", 4f);
                }
            }
            else if (dist > 6f) _lull = 0f;
        }
        // SCP-966 (sleep loss) and SCP-1440 (bad luck): hurts while you're close
        if (auraDps > 0f)
        {
            if (dist < auraRange)
            {
                _auraNear += dt;
                float rate = auraDps * (auraGrows ? 1f + _auraNear / 8f : 1f);
                _auraAcc += rate * dt;
                if (_auraAcc >= 1f)
                {
                    int n = (int)_auraAcc;
                    _auraAcc -= n;
                    p.Damage(n, deathCause != "" ? deathCause : Name());
                }
                if (Time.time > _touchCooldown && touchText != "") { _touchCooldown = Time.time + 8f; p.ShowFor(touchText, 4f); }
            }
            else { _auraNear = 0f; _auraAcc = 0f; }
        }
        // SCP-1013: meet its eyes and you're paralysed
        if (stare && dist < 25f && Time.time > _nextStare)
        {
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 eye = (face != null ? face.position : transform.position + Vector3.up);
            Vector3 to = eye - head.position;
            Vector3 back = -to; back.y = 0f;
            if (Vector3.Angle(head.rotation * Vector3.forward, to) < 15f && Vector3.Dot(transform.forward, back.normalized) > 0.4f && LineClear(head.position, eye))
            {
                _nextStare = Time.time + 20f;
                p.Sleep(8f);
                p.ShowFor("<color=#ff6060>You met " + Name() + "'s eyes. You can't move.</color>", 6f);
            }
        }
    }

    /// <summary>SCP-131: the eye pods swarm your feet when a dangerous SCP is close to you.</summary>
    private void WarnOfDanger(SCPPlayer p, Vector3 me)
    {
        if (Time.time < _nextWarn || facility == null || facility.entities == null) return;
        _nextWarn = Time.time + 1f;
        for (int i = 0; i < facility.entities.Length; i++)
        {
            SCPEntity e = facility.entities[i];
            if (e == null || e == this || !e.IsBreached() || !e.IsHostile()) continue;
            Vector3 d = e.transform.position - me;
            if (d.magnitude > 14f) continue;
            _nextWarn = Time.time + 10f;
            p.ShowFor("<color=#ffd040>SCP-131 spins around your feet, squeaking frantically. Something dangerous is close: " + e.Name() + ".</color>", 4f);
            return;
        }
    }

    /// <summary>SCP-966: only seen in infrared. With bare eyes you glimpse it up close, or for a flicker.</summary>
    private void UpdateVisibility()
    {
        if (!invisible || _renderers == null) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        bool show = false;
        if (lp != null)
        {
            Vector3 d = lp.GetPosition() - transform.position;
            show = d.magnitude < 2.2f || Random.value < 0.004f;
        }
        if (show == _shown) return;
        _shown = show;
        for (int i = 0; i < _renderers.Length; i++)
            if (_renderers[i] != null) _renderers[i].enabled = show;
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
        if (stunned && dormant) { postRot = new Vector3(-90f, 0f, 0f); postPos.y = 0.2f; }   // SCP-1120: flat on its back
        else if (stunned) postRot = new Vector3(0f, 0f, 70f * (kind == K682 ? 0.4f : 1f));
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
        if (scpId == "682-J") scale *= stunned ? 0.3f : 1f + 0.3f * Mathf.Sin(_animT * 0.25f);   // it changes size at will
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
        if (kind == K939 && mimicClips != null && mimicClips.Length > 0 && state != STUNNED && Time.time > _nextMimic)
        {
            bool first = _nextMimic == 0f;
            _nextMimic = Time.time + (state == CONTAINED ? Random.Range(25f, 50f) : Random.Range(9f, 18f));
            if (!first)
            {
                mimicIdx = Random.Range(0, mimicClips.Length);
                mimicSeq++;
            }
        }
        if (state == CONTAINED)
        {
            if (freeRoam && Time.time > _nextThink && CellOpen()) { Release(); return; }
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
        // only dangerous SCPs force doors open; the harmless ones (999, 131, Josie...) wait for someone to open them
        if (Time.time > _nextDoorCheck && kind != K106 && IsHostile())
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
                Vector3 c = new Vector3(tp.x < (cellMin.x + cellMax.x) / 2f ? cellMax.x : cellMin.x, homePos.y,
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
        Vector3 g = new Vector3(Random.Range(cellMin.x + 0.8f, cellMax.x - 0.8f), homePos.y, Random.Range(cellMin.z + 0.8f, cellMax.z - 0.8f));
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
            if (!dormant && Time.time > _stateEnd) { state = BREACHED; hp = regenerates ? Mathf.Max(1, MaxHp() / 2) : MaxHp(); }
            return;
        }
        if (petrifies && state == BREACHED)
        {
            // Procedure 1120-Epsilon: herd it back into its cell
            bool inCell = InCell(pos);
            if (!inCell) _leftCell = true;
            else if (_leftCell) { Recontain("was herded back into its cell (Procedure 1120-Epsilon)"); return; }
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
                if (appearsBehind && TryAppearBehind()) return;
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
            if (AppearBehind(pl, false)) return true;
        }
        return false;
    }

    private bool AppearBehind(VRCPlayerApi pl, bool force)
    {
        Vector3 feet = pl.GetPosition();
        if (InPocket(feet)) return false;
        VRCPlayerApi.TrackingData head = pl.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        Vector3 fwd = head.rotation * Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 chest = feet + Vector3.up * 1.2f;
        for (int a = 0; a < 4; a++)
        {
            // behind them first; if a wall is there, beside them
            Vector3 dir = Quaternion.Euler(0f, 180f + a * 90f, 0f) * fwd;
            Vector3 spot = feet + dir * 1.1f;
            if (!LineClear(chest, spot + Vector3.up * 1.2f)) continue;
            if (!Physics.Raycast(spot + Vector3.up * 1.2f, Vector3.down, 2.0f, LOS_MASK, QueryTriggerInteraction.Ignore)) continue;   // no floor there
            transform.SetPositionAndRotation(spot, Quaternion.LookRotation(feet - spot));
            _hasGoal = false;
            return true;
        }
        if (!force) return false;
        transform.SetPositionAndRotation(feet - fwd * 1.1f, Quaternion.LookRotation(fwd));
        _hasGoal = false;
        return true;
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

    /// <summary>SCP-268: whoever holds the Cap of Neglect goes unnoticed. Players in the SCP role are ignored too.</summary>
    private bool Hidden(VRCPlayerApi pl)
    {
        if (facility == null) return false;
        if (facility.IsScpPlayer(pl)) return true;
        if (facility.cap == null) return false;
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
        bool onPath = false;    // heading for a nav node (whose height is the floor or the step it stands on)

        if (!_direct && nav != null)
        {
            if (Time.time > _nextRepath)
            {
                _nextRepath = Time.time + 1f;
                _pathIdx = 0;
                _pathLen = 0;
                Vector3 eye = Vector3.up * 1.0f;
                if (Time.time < _noShortcut || Flat(_goal - pos) > 12f || Mathf.Abs(_goal.y - pos.y) > 2f || !BodyClear(pos, _goal))
                    _pathLen = nav.FindPath(nav.NearestNode(pos), nav.NearestNode(_goal), _path);
            }
            while (_pathIdx < _pathLen && Flat(nav.NodePos(_path[_pathIdx]) - pos) < 0.35f) _pathIdx++;
            if (_pathIdx < _pathLen)
            {
                // skip ahead when the goal itself is already in plain sight
                next = nav.NodePos(_path[_pathIdx]);
                onPath = true;
                if (_pathIdx == _pathLen - 1 && Mathf.Abs(_goal.y - pos.y) < 2f && BodyClear(pos, _goal)) { next = _goal; onPath = false; }
                // the next node is on another floor: this is an elevator, and it rides it (the main elevator's
                // landings are one above the other; a checkpoint lift's two cars can be far apart, so once it
                // stands in one car it comes out of the other)
                bool boarded = _pathIdx > 0 && Flat(nav.NodePos(_path[_pathIdx - 1]) - pos) < 1.0f;
                if (Mathf.Abs(next.y - pos.y) > 2f && (Flat(next - pos) < 4.5f || boarded))
                {
                    if (nav.LiftClosed(_path[_pathIdx]))
                    {
                        // the lift broke down under it: find another way (the emergency stairs)
                        _pathLen = 0;
                        _nextRepath = 0f;
                        return;
                    }
                    transform.position = next;
                    _pathIdx++;
                    return;
                }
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
            step = Mathf.Min(step, FreeDistance(pos, dir, step));          // never jumps through a wall or a shut door
            if (step < 0.05f) { Blocked(); return; }
            Vector3 jp = pos + dir * step;
            if (onPath) jp.y = Mathf.Lerp(pos.y, next.y, step / dist);     // up or down the stairs too
            transform.SetPositionAndRotation(jp, Quaternion.LookRotation(dir));
            return;
        }
        float stepLen = Mathf.Min(dist, _speed * Time.deltaTime);
        if (kind != K106)
        {
            // bodies are solid: walls, shut doors and glass stop them. Against a wall at an angle it slides along;
            // head-on (a shut door) it waits.
            float free = FreeDistance(pos, dir, stepLen);
            if (free < stepLen)
            {
                Vector3 slide = dir - _hitNormal * Vector3.Dot(dir, _hitNormal);
                slide.y = 0f;
                float sm = slide.magnitude;
                if (free > 0.002f) stepLen = free;
                else if (sm > 0.3f && FreeDistance(pos, slide / sm, stepLen * sm) >= stepLen * sm) { dir = slide / sm; stepLen *= sm; }
                else { Blocked(); return; }
            }
            else _blockedSince = 0f;
        }
        Vector3 np = pos + dir * stepLen;
        // walkers keep to the floor they are on, except on stairs: there the path's nodes climb (or drop) step by
        // step, and the walker follows the slope so it reaches each node's height as it gets there.
        // Phasers (106) sink and rise through the floors toward their goal.
        if (_direct) np.y = Mathf.MoveTowards(pos.y, next.y, _speed * Time.deltaTime);
        else if (onPath) np.y = Mathf.MoveTowards(pos.y, next.y, Mathf.Abs(next.y - pos.y) * stepLen / dist);
        else np.y = pos.y;
        transform.position = np;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 360f * Time.deltaTime), 0f);
    }

    private float _blockedSince, _noShortcut;
    private Vector3 _hitNormal;

    /// <summary>How far the body can move along dir (up to max) before it touches a wall, door or glass.</summary>
    private float FreeDistance(Vector3 pos, Vector3 dir, float max)
    {
        RaycastHit hit;
        float r = bodyRadius;
        // at chest height: walls, doors and glass, but not tables, crates or stair steps
        Vector3 o = pos + Vector3.up * 1.3f - dir * 0.05f;
        if (!Physics.SphereCast(o, r, dir, out hit, max + 0.05f, BODY_MASK, QueryTriggerInteraction.Ignore)) return max;
        _hitNormal = hit.normal;
        _hitNormal.y = 0f;
        float n = _hitNormal.magnitude;
        _hitNormal = n > 0.01f ? _hitNormal / n : -dir;
        return Mathf.Max(0f, hit.distance - 0.05f - 0.02f);
    }

    /// <summary>Could the body walk in a straight line from a to b?</summary>
    private bool BodyClear(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        d.y = 0f;
        float len = d.magnitude;
        if (len < 0.05f) return true;
        return FreeDistance(a, d / len, len) >= len;
    }

    /// <summary>Stuck against something: stop taking shortcuts and follow the paths; a wanderer picks somewhere else.</summary>
    private void Blocked()
    {
        if (_blockedSince == 0f) { _blockedSince = Time.time; return; }
        if (Time.time - _blockedSince < 1.5f) return;
        _blockedSince = 0f;
        _noShortcut = Time.time + 6f;
        _nextRepath = 0f;
        if (_goalIsWander) _hasGoal = false;
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        _hasGoal = false;
        _nextThink = 0f;
        _sState = -1;                       // a new owner sends its view of things straight away
        _nextSend = 0f;
        if (state == STUNNED || state == TRIGGERED || state == LURED) _stateEnd = 0f;
        if (state == ENRAGED) _stateEnd = Time.time + 60f;
    }
}

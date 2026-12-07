using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The site itself: random breaches, lockdown, the breach siren and red lights, the status
/// boards, facility-wide announcements, the Class-D cell block and the Site Director's console.
/// Also the site's power and lifts: generators trip (the lights dim and flicker, and the lifts they
/// power stop), lifts jam (often in a breach) and Elevator Control can switch any lift off. Anyone can
/// fix them at the breaker or maintenance panel; a Containment Engineer does it much faster.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCPFacility : UdonSharpBehaviour
{
    public SCPPlayer player;
    public SCPEntity[] entities;
    public SCPDoor[] doors;
    public SCPDoor[] cellBlockDoors;     // Class-D cells
    public SCPKeycard[] cards;
    public SCPItem[] items;
    public SCPGun[] guns;
    public SCPItem cap;                  // SCP-268: SCPs ignore whoever holds it
    public SCPBadge[] badges;            // who chose the SCP role: the hostile SCPs ignore them too
    public TextMeshPro[] boards;
    public Material lampMaterial;        // every ceiling light shares it: white normally, pulsing red in a breach
    public Color lampNormal = new Color(1f, 0.97f, 0.9f), lampAlarm = new Color(1f, 0.1f, 0.05f);
    public AudioSource[] sirens;     // ceiling speakers through the site
    private bool _sirenOn;
    public float minBreachMinutes = 4f, maxBreachMinutes = 8f;
    public int maxBreachedAtOnce = 3;

    [UdonSynced] public bool randomBreaches = true;
    [UdonSynced] public bool lockdown;
    [UdonSynced] public bool friendlyFire = true;   // can guns hurt other players?
    [UdonSynced] public string announcement = "All SCPs are contained. Have a productive shift.";
    [UdonSynced] public int announceSeq;
    // lifts: 0 main elevator (EZ / LCZ), 1 HCZ CP (LCZ / HCZ), 2 HCZ / SHCZ, 3 SHCZ / UHCZ
    // generators: 0 EZ, 1 LCZ, 2 HCZ
    [UdonSynced] public bool[] liftJam = new bool[4];
    [UdonSynced] public bool[] liftOff = new bool[4];
    [UdonSynced] public bool[] genDown = new bool[3];
    [UdonSynced] public bool randomFaults = true;
    [UdonSynced] public int[] deptDone = new int[9];   // jobs finished this session, per role

    public SCPMainLift mainLift;
    public SCPLift[] lifts;
    public SCPDuty duty;
    public TextMeshPro[] powerScreens;   // Elevator Control and the generator rooms
    public float minFaultMinutes = 5f, maxFaultMinutes = 10f;
    private int[] _liftGen = new int[] { 0, 1, 2, 2 };
    private float _nextFault, _nextBreachJam;
    private bool _lampDirty;
    private string _fixKey = "";
    private int _fixN;
    private float _fixLast;

    private int _shownSeq = -1;
    private float _nextBreach, _nextBoard;
    private bool _alarm;
    private string[] _log = new string[4];

    void Start()
    {
        _nextBreach = Time.time + Random.Range(2f, 4f) * 60f;   // the first one comes a bit sooner
        _nextFault = Time.time + Random.Range(minFaultMinutes, maxFaultMinutes) * 60f;
        _nextBreachJam = Time.time + 60f;
        SendCustomEventDelayedSeconds(nameof(RefreshLifts), 2f);
        if (lampMaterial != null) lampMaterial.SetColor("_Color", lampNormal);
        for (int i = 0; i < _log.Length; i++) _log[i] = "";
        _shownSeq = announceSeq;
        RefreshBoards();
    }

    // ------------------------------------------------------------------ the SCP role

    private int[] _scpIds = new int[32];
    private int _scpCount;
    private float _scpNext;

    /// <summary>Is this player playing an SCP? (The hostile SCPs leave them alone.)</summary>
    public bool IsScpPlayer(VRCPlayerApi pl)
    {
        if (pl == null || badges == null || badges.Length == 0) return false;
        if (Time.time > _scpNext)
        {
            _scpNext = Time.time + 0.5f;
            _scpCount = 0;
            for (int i = 0; i < badges.Length && _scpCount < _scpIds.Length; i++)
            {
                int h = badges[i] != null ? badges[i].Holder() : -1;
                if (h >= 0) _scpIds[_scpCount++] = h;
            }
        }
        int id = pl.playerId;
        for (int i = 0; i < _scpCount; i++) if (_scpIds[i] == id) return true;
        return false;
    }

    public void ClaimBadge()
    {
        if (badges == null) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return;
        int free = -1;
        for (int i = 0; i < badges.Length; i++)
        {
            if (badges[i] == null) continue;
            int h = badges[i].Holder();
            if (h == lp.playerId) return;               // already on the roster
            if (h < 0 && free < 0) free = i;
        }
        if (free >= 0) badges[free].Claim();
        _scpNext = 0f;
    }

    /// <summary>The local SCP player uses an ability on others: sent through their roster slot.</summary>
    public bool ScpStrike(int kind, int target, Vector3 pos, float radius)
    {
        if (badges == null) return false;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return false;
        for (int i = 0; i < badges.Length; i++)
            if (badges[i] != null && badges[i].Holder() == lp.playerId) { badges[i].Strike(kind, target, pos, radius); return true; }
        return false;
    }

    public void ReleaseBadge()
    {
        if (badges == null) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return;
        for (int i = 0; i < badges.Length; i++)
            if (badges[i] != null && badges[i].Holder() == lp.playerId) badges[i].Release();
        _scpNext = 0f;
    }

    // ------------------------------------------------------------------ announcements

    public void Announce(string msg)
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        announcement = msg;
        announceSeq++;
        RequestSerialization();
        ShowAnnouncement();
    }

    public override void OnDeserialization()
    {
        if (announceSeq != _shownSeq) ShowAnnouncement();
        RefreshBoards();
        if (lockdown != _shownLockdown) RefreshDoorLights();
        RefreshLifts();
    }

    private bool _shownLockdown;

    /// <summary>The checkpoint readers turn orange in a lockdown (doors don't poll for it every frame).</summary>
    private void RefreshDoorLights()
    {
        _shownLockdown = lockdown;
        if (doors == null) return;
        for (int i = 0; i < doors.Length; i++)
            if (doors[i] != null && doors[i].kind == SCPDoor.KIND_CHECKPOINT) doors[i].RefreshLights();
    }

    private void ShowAnnouncement()
    {
        _shownSeq = announceSeq;
        for (int i = _log.Length - 1; i > 0; i--) _log[i] = _log[i - 1];
        _log[0] = announcement;
        if (player != null) player.ShowFor("<size=70%>FACILITY ANNOUNCEMENT</size>\n" + announcement, 6f);
        RefreshBoards();
    }

    // ------------------------------------------------------------------ Site Director's console

    public void BreachRandom()
    {
        SCPEntity e = PickBreachCandidate();
        if (e == null) { if (player != null) player.Show("Every SCP that can breach is already out!"); return; }
        e.Breach();
    }

    public void ToggleRandom()
    {
        TakeOwner();
        randomBreaches = !randomBreaches;
        _nextBreach = Time.time + Random.Range(minBreachMinutes, maxBreachMinutes) * 60f;
        Announce("Random containment breaches are now <b>" + (randomBreaches ? "ON" : "OFF") + "</b>.");
    }

    public void ToggleLockdown()
    {
        TakeOwner();
        lockdown = !lockdown;
        if (lockdown && doors != null)
            for (int i = 0; i < doors.Length; i++)
                if (doors[i] != null && doors[i].kind == SCPDoor.KIND_CHECKPOINT) doors[i].SetOpen(false);
        RefreshDoorLights();
        Announce(lockdown ? "<color=#ff3030>FACILITY LOCKDOWN</color>: all checkpoints are sealed. Site Director (Level 5) only."
                          : "Lockdown lifted. Checkpoints are open to normal clearance again.");
    }

    public void ToggleFriendlyFire()
    {
        TakeOwner();
        friendlyFire = !friendlyFire;
        Announce("Friendly fire is now <b>" + (friendlyFire ? "ON" : "OFF") + "</b>" + (friendlyFire ? ": guns can hurt people." : ": guns only affect SCPs."));
    }

    /// <summary>SCP-1968: history is rewritten so one breach never happened (Apollyon first, then Keter). Returns its name, or "".</summary>
    public string RewriteOne()
    {
        if (entities == null) return "";
        SCPEntity best = null;
        int bestW = -1;
        for (int i = 0; i < entities.Length; i++)
        {
            SCPEntity e = entities[i];
            if (e == null || !e.IsBreached()) continue;
            int w = e.objectClass == "Apollyon" ? 10 : e.ClassWeight();
            if (w > bestW) { bestW = w; best = e; }
        }
        if (best == null) return "";
        best.Recontain("never breached: SCP-1968 rewrote history");
        return best.Name();
    }

    public void RecontainAll()
    {
        if (entities != null)
            for (int i = 0; i < entities.Length; i++)
                if (entities[i] != null && entities[i].IsBreached()) entities[i].Recontain("");
        VRCPlayerApi lp = Networking.LocalPlayer;
        Announce("Emergency recontainment complete" + (lp != null ? " (ordered by " + lp.displayName + ")" : "") + ". All SCPs are back in their cells.");
    }

    public void ResetItems()
    {
        if (cards != null) for (int i = 0; i < cards.Length; i++) if (cards[i] != null) cards[i].ResetHome();
        if (items != null) for (int i = 0; i < items.Length; i++) if (items[i] != null) items[i].ResetHome();
        if (guns != null) for (int i = 0; i < guns.Length; i++) if (guns[i] != null) guns[i].ResetHome();
        if (player != null) player.Show("Equipment returned to where it belongs (except things being held).");
    }

    // Class-D cell block console
    public void OpenCells() { SetCells(true); }
    public void CloseCells() { SetCells(false); }

    private void SetCells(bool open)
    {
        if (cellBlockDoors != null)
            for (int i = 0; i < cellBlockDoors.Length; i++)
                if (cellBlockDoors[i] != null) cellBlockDoors[i].SetOpen(open);
        if (player != null) player.Show(open ? "All Class-D cells opened." : "All Class-D cells closed.");
    }

    private void TakeOwner()
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
    }

    // ------------------------------------------------------------------ power and lifts

    public string LiftName(int i)
    {
        if (i == 0) return "Main Elevator";
        if (i == 1) return "HCZ CP lift";
        if (i == 2) return "SHCZ lift";
        return "UHCZ lift";
    }

    public string GenName(int g)
    {
        if (g == 0) return "EZ Generator";
        if (g == 1) return "LCZ Generator";
        return "HCZ Generator";
    }

    public bool LiftWorking(int i)
    {
        if (i < 0 || i >= 4) return true;
        return !liftJam[i] && !liftOff[i] && !genDown[_liftGen[i]];
    }

    /// <summary>Why a lift is down (and where to fix it), or "".</summary>
    public string LiftFault(int i)
    {
        if (i < 0 || i >= 4) return "";
        if (genDown[_liftGen[i]]) return "no power. Restart the " + GenName(_liftGen[i]) + ".";
        if (liftJam[i]) return "jammed. Use the maintenance panel by its door.";
        if (liftOff[i]) return "switched off at Elevator Control (Heavy Containment).";
        return "";
    }

    private bool AnyGenDown()
    {
        for (int g = 0; g < genDown.Length; g++) if (genDown[g]) return true;
        return false;
    }

    /// <summary>Everyone's lift panels, floor displays and power screens.</summary>
    public void RefreshLifts()
    {
        if (mainLift != null) mainLift.ShowState();
        if (lifts != null)
            for (int i = 0; i < lifts.Length; i++)
                if (lifts[i] != null) lifts[i].RefreshStatus();
        if (powerScreens == null) return;
        string t = "<b>POWER AND LIFTS</b>\n<size=75%>";
        for (int g = 0; g < 3; g++)
            t += GenName(g) + ":  " + (genDown[g] ? "<color=#ff4030>OFFLINE</color>" : "<color=#5fe35f>running</color>") + "\n";
        t += "\n";
        for (int i = 0; i < 4; i++)
            t += LiftName(i) + ":  " + (LiftWorking(i) ? "<color=#5fe35f>in service</color>"
                : genDown[_liftGen[i]] ? "<color=#ff4030>NO POWER</color>"
                : liftJam[i] ? "<color=#ff4030>JAMMED</color>" : "<color=#ffd040>SWITCHED OFF</color>") + "\n";
        t += "</size>";
        for (int i = 0; i < powerScreens.Length; i++)
            if (powerScreens[i] != null) powerScreens[i].text = t;
    }

    // Elevator Control: switch a lift off (to trap something on its floor) or back on
    public void ToggleLift0() { ToggleLift(0); }
    public void ToggleLift1() { ToggleLift(1); }
    public void ToggleLift2() { ToggleLift(2); }
    public void ToggleLift3() { ToggleLift(3); }

    private void ToggleLift(int i)
    {
        TakeOwner();
        liftOff[i] = !liftOff[i];
        RefreshLifts();
        Announce("Elevator Control: the <b>" + LiftName(i) + "</b> is " + (liftOff[i] ? "<color=#ffd040>switched OFF</color>. Use the emergency stairs." : "back in service."));
    }

    // the maintenance panels by each lift door, and the generators' breaker panels
    public void RepairLift0() { Repair(0, false); }
    public void RepairLift1() { Repair(1, false); }
    public void RepairLift2() { Repair(2, false); }
    public void RepairLift3() { Repair(3, false); }
    public void RestartGen0() { Repair(0, true); }
    public void RestartGen1() { Repair(1, true); }
    public void RestartGen2() { Repair(2, true); }

    private void Repair(int i, bool gen)
    {
        bool broken = gen ? genDown[i] : liftJam[i];
        if (!broken)
        {
            if (player != null) player.Show(gen ? "The " + GenName(i) + " is running normally."
                : "The " + LiftName(i) + (LiftWorking(i) ? " is working fine." : " isn't jammed: it has " + LiftFault(i)));
            return;
        }
        string key = (gen ? "g" : "l") + i;
        if (key != _fixKey || Time.time - _fixLast > 5f) { _fixKey = key; _fixN = 0; }
        if (Time.time - _fixLast < 0.4f) return;
        _fixLast = Time.time;
        _fixN++;
        int role = player != null ? player.role : 0;
        bool pro = role == SCPPlayer.ROLE_ENGINEER || role == SCPPlayer.ROLE_DIRECTOR;
        int need = pro ? 4 : 12;
        if (_fixN < need)
        {
            if (player != null) player.ShowFor((gen ? "Resetting the breakers" : "Freeing the jammed car") + "... " + _fixN + " / " + need +
                (pro ? "" : "\n<size=70%>A Containment Engineer would do this much faster.</size>"), 3f);
            return;
        }
        _fixKey = "";
        TakeOwner();
        if (gen) genDown[i] = false; else liftJam[i] = false;
        RefreshLifts();
        VRCPlayerApi lp = Networking.LocalPlayer;
        string who = lp != null ? " by " + lp.displayName : "";
        Announce(gen ? "Power restored: the <b>" + GenName(i) + "</b> is back online" + who + "."
                     : "The <b>" + LiftName(i) + "</b> has been repaired" + who + ".");
        if (role == SCPPlayer.ROLE_ENGINEER && duty != null) duty.Credit();
    }

    private void TripGen(int g, string why)
    {
        TakeOwner();
        genDown[g] = true;
        RefreshLifts();
        string out_ = "";
        for (int i = 0; i < 4; i++) if (_liftGen[i] == g) out_ += (out_ == "" ? "" : ", ") + LiftName(i);
        Announce("<color=#ff8a40>POWER FAILURE</color>: the <b>" + GenName(g) + "</b> " + why + ". Out of service: " + out_ +
                 ". Engineers: restart it at its breaker panel.");
    }

    private void JamLift(int i, string why)
    {
        TakeOwner();
        liftJam[i] = true;
        RefreshLifts();
        Announce("<color=#ff8a40>LIFT FAILURE</color>: the <b>" + LiftName(i) + "</b> " + why + ". Use the emergency stairs. Engineers: fix it at its maintenance panel.");
    }

    // Site Director
    public void PowerFailure()
    {
        int n = 0;
        for (int g = 0; g < 3; g++) if (!genDown[g]) n++;
        if (n == 0) { if (player != null) player.Show("Every generator is already down."); return; }
        int k = Random.Range(0, n);
        for (int g = 0; g < 3; g++) if (!genDown[g] && k-- == 0) { TripGen(g, "has been shut down from the Control Room"); return; }
    }

    public void JamRandomLift()
    {
        int i = RandomJammable();
        if (i < 0) { if (player != null) player.Show("Every lift is already jammed."); return; }
        JamLift(i, "has been jammed from the Control Room");
    }

    public void RestoreAll()
    {
        TakeOwner();
        for (int g = 0; g < 3; g++) genDown[g] = false;
        for (int i = 0; i < 4; i++) { liftJam[i] = false; liftOff[i] = false; }
        RefreshLifts();
        Announce("All generators are running and every lift is back in service.");
    }

    public void ToggleRandomFaults()
    {
        TakeOwner();
        randomFaults = !randomFaults;
        _nextFault = Time.time + Random.Range(minFaultMinutes, maxFaultMinutes) * 60f;
        Announce("Random power and lift failures are now <b>" + (randomFaults ? "ON" : "OFF") + "</b>.");
    }

    private int RandomJammable()
    {
        int n = 0;
        for (int i = 0; i < 4; i++) if (!liftJam[i]) n++;
        if (n == 0) return -1;
        int k = Random.Range(0, n);
        for (int i = 0; i < 4; i++) if (!liftJam[i] && k-- == 0) return i;
        return -1;
    }

    // ------------------------------------------------------------------ department work

    public void CreditDept(int role)
    {
        if (role <= 0 || role >= deptDone.Length) return;
        TakeOwner();
        deptDone[role]++;
        RequestSerialization();
        RefreshBoards();
    }

    /// <summary>Urgent work for a role (shown above its task), or "".</summary>
    public string Priority(int role)
    {
        if (role == SCPPlayer.ROLE_ENGINEER || role == SCPPlayer.ROLE_DIRECTOR)
        {
            for (int g = 0; g < 3; g++)
                if (genDown[g]) return "Restart the <b>" + GenName(g) + "</b> at its breaker panel";
            for (int i = 0; i < 4; i++)
                if (liftJam[i]) return "The <b>" + LiftName(i) + "</b> is jammed: maintenance panel by its door";
        }
        if (role == SCPPlayer.ROLE_MTF || role == SCPPlayer.ROLE_SECURITY)
        {
            SCPEntity e = FirstHostileBreach();
            if (e != null)
            {
                SCPNav nav = player != null ? player.nav : null;
                string where = nav != null ? nav.RoomName(nav.RoomAt(e.transform.position)) : "";
                if (role == SCPPlayer.ROLE_MTF) return "Recontain <b>" + e.Name() + "</b>" + (where != "" ? " (" + where + ")" : "");
                return "<b>" + e.Name() + "</b> is loose" + (where != "" ? " in " + where : "") + ": guard the checkpoints, or shut its lifts at Elevator Control";
            }
        }
        if (role == SCPPlayer.ROLE_MEDICAL && FirstHostileBreach() != null)
            return "Breach in progress: stay ready to patch people up";
        return "";
    }

    private SCPEntity FirstHostileBreach()
    {
        if (entities == null) return null;
        for (int i = 0; i < entities.Length; i++)
            if (entities[i] != null && entities[i].IsBreached() && entities[i].IsHostile()) return entities[i];
        return null;
    }

    // ------------------------------------------------------------------ helpers used by SCPs and items

    /// <summary>SCP-005 used (trigger pulled) near a door opens/closes the nearest one.</summary>
    public void UseCardNear(Vector3 p, int level)
    {
        SCPDoor best = null;
        float bestD = 2.4f;
        if (doors != null)
            for (int i = 0; i < doors.Length; i++)
            {
                SCPDoor d = doors[i];
                if (d == null) continue;
                float dist = Vector3.Distance(d.Center(), p);
                if (dist < bestD) { bestD = dist; best = d; }
            }
        if (best != null) best.UseCard(level);
        else if (player != null) player.Show("Hold it next to a door and pull the trigger to open it.");
    }

    /// <summary>The closest door within range, or null.</summary>
    public SCPDoor NearestDoor(Vector3 p, float range)
    {
        SCPDoor best = null;
        float bestD = range;
        if (doors != null)
            for (int i = 0; i < doors.Length; i++)
            {
                SCPDoor d = doors[i];
                if (d == null) continue;
                float dist = Vector3.Distance(d.Center(), p);
                if (dist < bestD) { bestD = dist; best = d; }
            }
        return best;
    }

    /// <summary>Where is everything? (SCP-179 points it out.) The breached SCPs and the room each one is in.</summary>
    public string BreachReport()
    {
        string t = "";
        SCPNav nav = player != null ? player.nav : null;
        if (entities != null)
            for (int i = 0; i < entities.Length; i++)
            {
                SCPEntity e = entities[i];
                if (e == null || !e.IsBreached()) continue;
                string where = nav != null ? nav.RoomName(nav.RoomAt(e.transform.position)) : "";
                t += e.Name() + ": " + (where != "" ? where : "somewhere dark") + "\n";
            }
        return t;
    }

    /// <summary>A breached SCP walks into closed doors: they burst open (asked of the door's owner).
    /// During a lockdown the checkpoints hold.</summary>
    public void OpenDoorsNear(Vector3 p, float range)
    {
        if (doors == null) return;
        for (int i = 0; i < doors.Length; i++)
        {
            SCPDoor d = doors[i];
            if (d == null || d.isOpen || d.kind == SCPDoor.KIND_BARS) continue;
            if (lockdown && d.kind == SCPDoor.KIND_CHECKPOINT) continue;
            Vector3 c = d.Center();
            if (Mathf.Abs(c.y - p.y) > 2f) continue;      // a door on another floor
            c.y = p.y;
            if (Vector3.Distance(c, p) < range)
                d.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetForceOpen");
        }
    }

    /// <summary>The closest switched-on sound decoy within range (SCP-939's favourite noise), or null.</summary>
    public SCPItem LoudestDecoy(Vector3 p, float range)
    {
        SCPItem best = null;
        float bestD = range;
        if (items == null) return null;
        for (int i = 0; i < items.Length; i++)
        {
            SCPItem it = items[i];
            if (it == null || !it.active || it.itemType != "decoy") continue;
            float d = Vector3.Distance(it.transform.position, p);
            if (d < bestD) { bestD = d; best = it; }
        }
        return best;
    }

    private SCPEntity PickBreachCandidate()
    {
        if (entities == null) return null;
        int total = 0;
        for (int i = 0; i < entities.Length; i++)
            if (entities[i] != null && !entities[i].IsBreached()) total += entities[i].ClassWeight();
        if (total == 0) return null;
        int r = Random.Range(0, total);
        for (int i = 0; i < entities.Length; i++)
        {
            SCPEntity e = entities[i];
            if (e == null || e.IsBreached()) continue;
            r -= e.ClassWeight();
            if (r < 0) return e;
        }
        return null;
    }

    private int BreachedCount()
    {
        int n = 0;
        if (entities != null)
            for (int i = 0; i < entities.Length; i++)
                if (entities[i] != null && entities[i].IsBreached()) n++;
        return n;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        // random breaches, run by whoever owns the facility
        if (Networking.IsOwner(gameObject) && randomBreaches && Time.time > _nextBreach)
        {
            _nextBreach = Time.time + Random.Range(minBreachMinutes, maxBreachMinutes) * 60f;
            if (BreachedCount() < maxBreachedAtOnce && VRCPlayerApi.GetPlayerCount() > 0)
            {
                SCPEntity e = PickBreachCandidate();
                if (e != null) e.Breach();
            }
        }

        // random power cuts and lift jams (more lifts jam while something hostile is loose)
        if (Networking.IsOwner(gameObject) && randomFaults && VRCPlayerApi.GetPlayerCount() > 0)
        {
            if (Time.time > _nextFault)
            {
                _nextFault = Time.time + Random.Range(minFaultMinutes, maxFaultMinutes) * 60f;
                if (Random.value < 0.5f)
                {
                    int g = Random.Range(0, 3);
                    if (!genDown[g]) TripGen(g, Random.value < 0.5f ? "has overheated and tripped" : "has blown a fuse");
                }
                else
                {
                    int i = RandomJammable();
                    if (i >= 0) JamLift(i, "has jammed between floors");
                }
            }
            if (Time.time > _nextBreachJam)
            {
                _nextBreachJam = Time.time + 60f;
                if (BreachedHostile() && Random.value < 0.12f)
                {
                    int i = RandomJammable();
                    if (i >= 0) JamLift(i, "was damaged in the breach");
                }
            }
        }

        _alarm = BreachedHostile();
        bool dim = AnyGenDown();
        if (lampMaterial != null)
        {
            if (_alarm || dim)
            {
                Color c = _alarm ? Color.Lerp(lampNormal * 0.35f, lampAlarm, 0.5f + 0.5f * Mathf.Sin(Time.time * 4f)) : lampNormal;
                if (dim) c *= Random.value < 0.04f ? 0.06f : 0.4f;     // emergency power: dim, and flickering
                lampMaterial.SetColor("_Color", c);
                _lampDirty = true;
            }
            else if (_lampDirty)
            {
                _lampDirty = false;
                lampMaterial.SetColor("_Color", lampNormal);
            }
        }
        if (sirens != null)
        {
            bool want = _alarm && (player == null || !player.sirenMuted);
            if (want != _sirenOn)
            {
                _sirenOn = want;
                for (int i = 0; i < sirens.Length; i++)
                {
                    if (sirens[i] == null) continue;
                    if (want) sirens[i].Play(); else sirens[i].Stop();
                }
            }
        }

        if (Time.time > _nextBoard)
        {
            _nextBoard = Time.time + 1f;
            RefreshBoards();
        }
    }

    private bool BreachedHostile()
    {
        if (entities == null) return false;
        for (int i = 0; i < entities.Length; i++)
            if (entities[i] != null && entities[i].IsBreached() && entities[i].IsHostile()) return true;
        return false;
    }

    private void RefreshBoards()
    {
        if (boards == null || boards.Length == 0) return;
        string t = "<b>SITE STATUS</b>\n<size=60%>";
        int total = 0, contained = 0, shown = 0;
        string breached = "";
        if (entities != null)
            for (int i = 0; i < entities.Length; i++)
            {
                SCPEntity e = entities[i];
                if (e == null) continue;
                total++;
                if (!e.IsBreached()) { contained++; continue; }
                if (++shown > 8) continue;
                breached += e.Name() + "  <color=#9aa0a6>" + e.objectClass + "</color>   " + e.StateText() + "\n";
            }
        t += "Mobile SCPs contained: <b>" + contained + " / " + total + "</b>\n";
        if (breached == "") t += "<color=#5fe35f>No active containment breaches.</color>\n";
        else t += breached + (shown > 8 ? "<color=#9aa0a6>...and " + (shown - 8) + " more</color>\n" : "");
        string power = "";
        for (int g = 0; g < 3; g++) if (genDown[g]) power += (power == "" ? "" : ", ") + GenName(g);
        string down = "";
        for (int i = 0; i < 4; i++) if (!LiftWorking(i)) down += (down == "" ? "" : ", ") + LiftName(i);
        if (power != "") t += "<color=#ff8a40>Power failure:</color> " + power + "\n";
        if (down != "") t += "<color=#ff8a40>Lifts out of service:</color> " + down + "\n";
        string work = "";
        string[] dept = new string[] { "", "Class-D", "Research", "Security", "MTF", "Medical", "Engineering", "Director" };
        for (int r = 1; r < deptDone.Length && r < dept.Length; r++)
            if (deptDone[r] > 0) work += (work == "" ? "" : "  ") + dept[r] + " " + deptDone[r];
        if (work != "") t += "Jobs done: " + work + "\n";
        t += "\nRandom breaches: " + (randomBreaches ? "<color=#ffd040>ON</color>" : "OFF") +
             "     Lockdown: " + (lockdown ? "<color=#ff3030>ACTIVE</color>" : "off") + "\n";
        t += "</size><size=45%>";
        for (int i = 0; i < _log.Length; i++)
            if (_log[i] != null && _log[i] != "") t += "\n> " + _log[i];
        t += "</size>";
        for (int i = 0; i < boards.Length; i++)
            if (boards[i] != null) boards[i].text = t;
    }
}

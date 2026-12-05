using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The site itself: random breaches, lockdown, the breach siren and red lights, the status
/// boards, facility-wide announcements, the Class-D cell block and the Site Director's console.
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
    public TextMeshPro[] boards;
    public Material lampMaterial;        // every ceiling light shares it: white normally, pulsing red in a breach
    public Color lampNormal = new Color(1f, 0.97f, 0.9f), lampAlarm = new Color(1f, 0.1f, 0.05f);
    public AudioSource siren;
    public float minBreachMinutes = 4f, maxBreachMinutes = 8f;
    public int maxBreachedAtOnce = 3;

    [UdonSynced] public bool randomBreaches = true;
    [UdonSynced] public bool lockdown;
    [UdonSynced] public bool friendlyFire = true;   // can guns hurt other players?
    [UdonSynced] public string announcement = "All SCPs are contained. Have a productive shift.";
    [UdonSynced] public int announceSeq;

    private int _shownSeq = -1;
    private float _nextBreach, _nextBoard;
    private bool _alarm;
    private string[] _log = new string[4];

    void Start()
    {
        _nextBreach = Time.time + Random.Range(2f, 4f) * 60f;   // the first one comes a bit sooner
        if (lampMaterial != null) lampMaterial.SetColor("_Color", lampNormal);
        for (int i = 0; i < _log.Length; i++) _log[i] = "";
        _shownSeq = announceSeq;
        RefreshBoards();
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
        Announce(lockdown ? "<color=#ff3030>FACILITY LOCKDOWN</color>: all checkpoints are sealed. Level 5 keycards only."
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
        if (player != null) player.Show("Keycards and equipment returned to their desks (except ones being held).");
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

    // ------------------------------------------------------------------ helpers used by SCPs and items

    /// <summary>A keycard used (trigger pulled) near a door opens/closes the nearest one.</summary>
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
        else if (player != null) player.Show("Level " + level + " keycard. Hold it next to a door and pull the trigger to open it.");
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

        bool alarm = BreachedHostile();
        if (alarm != _alarm)
        {
            _alarm = alarm;
            if (!alarm && lampMaterial != null) lampMaterial.SetColor("_Color", lampNormal);
        }
        if (_alarm && lampMaterial != null)
            lampMaterial.SetColor("_Color", Color.Lerp(lampNormal * 0.35f, lampAlarm, 0.5f + 0.5f * Mathf.Sin(Time.time * 4f)));
        if (siren != null)
        {
            bool want = _alarm && (player == null || !player.sirenMuted);
            if (want && !siren.isPlaying) siren.Play();
            else if (!want && siren.isPlaying) siren.Stop();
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

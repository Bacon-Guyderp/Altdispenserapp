using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Your department's to-do list (local to you). Every role gets a job at a time: a station
/// somewhere in the site, marked with a floating arrow that only you can see, and a task line
/// under your messages saying where it is. Finish it and the next one comes up. Urgent work
/// (a dead generator for an engineer, a loose SCP for the MTF) shows above it as a PRIORITY.
/// Finished jobs count toward your department's tally on the site status boards.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPDuty : UdonSharpBehaviour
{
    public SCPPlayer player;
    public SCPFacility facility;
    public SCPJob[] jobs;
    public AudioSource doneSound;

    private SCPJob _cur, _last;
    private int _count, _done;
    private float _lastPress, _nextPick, _nextHud;
    private int _shownRole = -1;

    void Update()
    {
        if (player == null) return;
        int role = player.role;
        if (role != _shownRole)
        {
            _shownRole = role;
            _done = 0;
            SetCurrent(null);
            _nextPick = Time.time + 2f;
        }
        if (role == SCPPlayer.ROLE_NONE) { player.taskLine = ""; return; }
        if (_cur == null && Time.time > _nextPick) SetCurrent(Pick(role));
        if (Time.time > _nextHud)
        {
            _nextHud = Time.time + 0.5f;
            player.taskLine = Line(role);
        }
    }

    private string Line(int role)
    {
        string t = "";
        string pri = facility != null ? facility.Priority(role) : "";
        if (pri != "") t = "<color=#ff8a40>PRIORITY</color>  " + pri + "\n";
        if (_cur != null)
        {
            t += "<color=#ffd040>TASK</color>  " + _cur.title + "  <color=#9aa0a6>" + Where(_cur) + "</color>";
            if (_count > 0) t += "  " + _count + "/" + _cur.presses;
        }
        else if (pri == "") t += "<color=#9aa0a6>Waiting for your next task...</color>";
        if (_done > 0) t += "  <color=#5fe35f>(" + _done + " done)</color>";
        return t;
    }

    /// <summary>"Research Lab 1, 23 m, 1 floor down".</summary>
    private string Where(SCPJob j)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return j.roomName;
        Vector3 me = lp.GetPosition(), there = j.transform.position;
        Vector3 flat = there - me;
        flat.y = 0f;
        string s = j.roomName + ", " + Mathf.RoundToInt(flat.magnitude) + " m";
        float dy = there.y - me.y;
        int floors = Mathf.RoundToInt(Mathf.Abs(dy) / 14f);
        if (Mathf.Abs(dy) > 6f && floors == 0) floors = 1;
        if (Mathf.Abs(dy) > 3f && floors == 0) s += dy > 0 ? ", upstairs" : ", downstairs";
        else if (floors > 0) s += ", " + floors + (floors == 1 ? " floor " : " floors ") + (dy > 0 ? "up" : "down");
        return s;
    }

    private SCPJob Pick(int role)
    {
        if (jobs == null) return null;
        int n = 0;
        for (int i = 0; i < jobs.Length; i++)
            if (jobs[i] != null && jobs[i].role == role && jobs[i].firstStep && jobs[i] != _last) n++;
        if (n == 0) return null;
        int k = Random.Range(0, n);
        for (int i = 0; i < jobs.Length; i++)
            if (jobs[i] != null && jobs[i].role == role && jobs[i].firstStep && jobs[i] != _last && k-- == 0) return jobs[i];
        return null;
    }

    private void SetCurrent(SCPJob j)
    {
        if (_cur != null && _cur.marker != null) _cur.marker.SetActive(false);
        _cur = j;
        _count = 0;
        if (_cur != null && _cur.marker != null) _cur.marker.SetActive(true);
    }

    /// <summary>Reception console: swap your task for another one.</summary>
    public void Skip()
    {
        if (player == null || player.role == SCPPlayer.ROLE_NONE) return;
        _last = _cur;
        SetCurrent(Pick(player.role));
        player.Show(_cur != null ? "New task: <b>" + _cur.title + "</b> (" + _cur.roomName + ")" : "Nothing else to do right now.");
    }

    /// <summary>A job station was pressed.</summary>
    public void Work(SCPJob job)
    {
        if (player == null) return;
        int role = player.role;
        if (role == SCPPlayer.ROLE_NONE) { player.Show("Pick a role at Personnel Intake first."); return; }
        if (job.role != role) { player.Show("That's a job for the " + player.RoleName(job.role) + "s."); return; }
        if (job != _cur)
        {
            if (!job.firstStep)
            {
                player.Show(_cur != null ? "Not this one yet: <b>" + _cur.title + "</b> first." : "That job starts somewhere else.");
                return;
            }
            SetCurrent(job);    // took on that job instead
        }
        if (Time.time - _lastPress < 0.4f) return;
        _lastPress = Time.time;
        _count++;
        if (_count < job.presses)
        {
            player.ShowFor(job.verb + "... " + _count + " / " + job.presses, 2f);
            return;
        }
        if (job.next != null)
        {
            SetCurrent(job.next);
            if (doneSound != null) doneSound.Play();
            player.ShowFor("Done. Next: <b>" + _cur.title + "</b>\n<size=70%>" + _cur.roomName + "</size>", 6f);
            return;
        }
        _last = job;
        SetCurrent(null);
        _nextPick = Time.time + 4f;
        Credit();
        player.ShowFor("<color=#5fe35f>Task complete!</color> " + _done + " done this shift.\n<size=70%>Your next task comes up in a moment.</size>", 5f);
    }

    /// <summary>A finished job (or an urgent repair) for your department's tally.</summary>
    public void Credit()
    {
        _done++;
        if (doneSound != null) doneSound.Play();
        if (facility != null && player != null) facility.CreditDept(player.role);
    }
}

using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// SCP-914 "The Clockwork". Put things in the Intake booth, turn the dial and press Refine (or the big red
/// ACTIVATE button). About 8 seconds later each object is refined by its recipe (see make_layout.py REFINE_914):
///   Rough / Coarse  ground up: scraps come out (or nothing at all)
///   1:1             something equivalent comes out (or the same thing)
///   Fine            an improved version
///   Very Fine       something remarkable... or it comes apart (1 in 4)
/// Objects without a recipe: Rough and Coarse destroy them, 1:1 and Fine pass them through, Very Fine 60/40.
/// The results wait in a stash under the floor; a destroyed object goes back where it came from.
/// Anyone standing in the intake booth is refined too.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCP914 : UdonSharpBehaviour
{
    public SCPFacility facility;
    public Vector3 intakeMin, intakeMax;    // world-space box inside the intake booth
    public Transform output;                // where refined items come out
    public Transform dialNeedle;
    public TextMeshPro dialLabel;
    public Transform[] gears;
    public AudioSource sound;
    public float runSeconds = 8f;
    public string[] recipes;                // "input|rough|coarse|1:1|fine|very fine"
    public SCPItem[] pool;                  // the results, in the stash
    public string[] poolKey;
    public float stashY = -1000f;           // a result below this is still in the stash

    [UdonSynced] public int setting = 2;
    [UdonSynced] public bool running;

    private string[] _names = { "ROUGH", "COARSE", "1:1", "FINE", "VERY FINE" };
    private SCPItem[] _pending = new SCPItem[16];
    private int _pendingCount;
    private float _spin;

    void Start() { ShowDial(); }

    public void DialLeft() { Turn(-1); }
    public void DialRight() { Turn(1); }

    private void Turn(int d)
    {
        if (running) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        setting = Mathf.Clamp(setting + d, 0, 4);
        RequestSerialization();
        ShowDial();
    }

    private bool InIntake(Vector3 q)
    {
        return q.x >= intakeMin.x && q.x <= intakeMax.x && q.y >= intakeMin.y && q.y <= intakeMax.y && q.z >= intakeMin.z && q.z <= intakeMax.z;
    }

    public void Run()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (running) { if (p != null) p.Show("SCP-914 is already running."); return; }
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        _pendingCount = 0;
        if (facility != null && facility.items != null)
            for (int i = 0; i < facility.items.Length && _pendingCount < _pending.Length; i++)
            {
                SCPItem c = facility.items[i];
                if (c == null || c.IsHeld() || !InIntake(c.transform.position)) continue;
                Networking.SetOwner(Networking.LocalPlayer, c.gameObject);
                _pending[_pendingCount++] = c;
            }
        running = true;
        RequestSerialization();
        SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetRunFx");
        if (p != null) p.Show(_pendingCount > 0 ? "SCP-914 is refining " + _pendingCount + " object(s) on <b>" + _names[setting] + "</b>..."
                                                 : "SCP-914 runs on <b>" + _names[setting] + "</b>... but the intake booth is empty.\n<size=70%>Put something from the supply table in the Intake booth first.</size>");
        SendCustomEventDelayedSeconds(nameof(Finish), runSeconds);
    }

    /// <summary>What this recipe makes of an object on the current setting: "" nothing, "=" itself, else a result key.
    /// null when there is no recipe for it.</summary>
    private string Result(SCPItem c)
    {
        if (recipes == null) return null;
        string key = c.refineKey != "" ? c.refineKey : c.itemType;
        for (int i = 0; i < recipes.Length; i++)
        {
            string r = recipes[i];
            if (!r.StartsWith(key + "|")) continue;
            // field 1 + setting of "input|rough|coarse|1:1|fine|very fine"
            int start = 0;
            for (int n = 0; n < 1 + setting; n++)
            {
                int bar = r.IndexOf("|", start);
                if (bar < 0) return null;
                start = bar + 1;
            }
            int end = r.IndexOf("|", start);
            return end < 0 ? r.Substring(start) : r.Substring(start, end - start);
        }
        return null;
    }

    /// <summary>A result for this key: one still in the stash if possible, otherwise one lying about (not held, not
    /// already chosen this run).</summary>
    private SCPItem Take(string key, bool[] taken)
    {
        if (pool == null || poolKey == null) return null;
        int loose = -1;
        for (int i = 0; i < pool.Length; i++)
        {
            SCPItem t = pool[i];
            if (t == null || taken[i] || i >= poolKey.Length || poolKey[i] != key || t.IsHeld() || Pending(t)) continue;
            if (t.transform.position.y < stashY) { taken[i] = true; return t; }
            if (loose < 0) loose = i;
        }
        if (loose < 0) return null;
        taken[loose] = true;
        return pool[loose];
    }

    private bool Pending(SCPItem t)
    {
        for (int i = 0; i < _pendingCount; i++) if (_pending[i] == t) return true;
        return false;
    }

    public void Finish()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        bool[] taken = new bool[pool != null ? pool.Length : 0];
        string report = "";
        int outN = 0;
        for (int i = 0; i < _pendingCount; i++)
        {
            SCPItem c = _pending[i];
            if (c == null) continue;
            string res = Result(c);
            if (res == null) res = setting <= 1 ? "" : (setting == 4 && Random.value < 0.4f ? "" : "=");
            else if (setting == 4 && res != "=" && res != "" && Random.value < 0.25f) res = "dust";     // it comes apart
            string before = Name(c);
            SCPItem made = null;
            if (res == "=") made = c;
            else if (res != "")
            {
                made = Take(res, taken);
                if (made == null) made = c;         // nothing in the stash: it comes out as it went in
            }
            if (made != c) c.ResetHome();
            if (made != null)
            {
                Vector3 jitter = new Vector3((outN % 4) * 0.25f - 0.375f, 0.05f + 0.1f * (outN / 4), (outN % 2) * 0.2f - 0.1f);
                made.MoveTo(output.position + output.rotation * jitter, output.rotation);
                outN++;
            }
            if (report.Length < 400)
                report += "\n" + before + "  →  " + (made == null ? "<i>nothing</i>" : made == c && res == "=" ? "the same " + before : Name(made));
        }
        for (int i = 0; i < _pending.Length; i++) _pending[i] = null;
        _pendingCount = 0;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        running = false;
        RequestSerialization();
        SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetRefinePeople");
        if (p != null && report != "") p.ShowFor("<b>SCP-914 (" + _names[setting] + ")</b><size=75%>" + report + "</size>", 7f);
    }

    private string Name(SCPItem c)
    {
        if (c.itemType == "part") return c.PartName();
        if (c.itemType == "food" && c.label != "") return c.label;
        if (c.itemType == "stungun") return "stun gun";
        if (c.itemType == "decoy") return "sound decoy";
        if (c.itemType == "pill") return "SCP-500 pill";
        return c.itemType;
    }

    /// <summary>Everyone checks whether they were standing in the intake booth.</summary>
    public void NetRefinePeople()
    {
        _spin = 0f;
        VRCPlayerApi lp = Networking.LocalPlayer;
        SCPPlayer p = facility != null ? facility.player : null;
        if (lp == null || p == null || !InIntake(lp.GetPosition() + Vector3.up * 0.1f)) return;
        if (setting == 0) { p.Die("Refined by SCP-914 on Rough"); return; }
        Vector3 to = output.position + output.rotation * new Vector3(0f, -0.55f, -0.3f);
        lp.TeleportTo(to, output.rotation);
        if (setting == 1)
        {
            p.ShowFor("<b>SCP-914 (COARSE)</b>\nYou come out of the output booth in several places at once. Somehow you're still alive.", 6f);
            p.Damage(70, "Refined by SCP-914 on Coarse");
        }
        else if (setting == 2) p.ShowFor("<b>SCP-914 (1:1)</b>\nYou step out of the output booth. Everything seems the same. Your left hand is now your right.", 6f);
        else if (setting == 3)
        {
            p.HealHp();
            p.StartEffect("speed", 60f);
            p.ShowFor("<b>SCP-914 (FINE)</b>\n<color=#60ff60>You feel healthier, sharper and faster than you've ever been.</color>", 6f);
        }
        else if (Random.value < 0.5f) p.Die("Refined by SCP-914 on Very Fine");
        else
        {
            p.HealHp();
            p.StartEffect("boost", 45f);
            p.Protect(30f);
            p.ShowFor("<b>SCP-914 (VERY FINE)</b>\n<color=#ffd040>You can hear colours. Nothing can hurt you, for now, and you're terrifyingly fast.</color>", 7f);
        }
    }

    public void NetRunFx()
    {
        if (sound != null) sound.Play();
        _spin = runSeconds;
    }

    public override void OnDeserialization() { ShowDial(); }

    private void ShowDial()
    {
        setting = Mathf.Clamp(setting, 0, 4);
        if (dialLabel != null) dialLabel.text = _names[setting];
        if (dialNeedle != null) dialNeedle.localRotation = Quaternion.Euler(0f, 0f, 60f - 30f * setting);
    }

    void Update()
    {
        if (_spin <= 0f || gears == null) return;
        _spin -= Time.deltaTime;
        for (int i = 0; i < gears.Length; i++)
            if (gears[i] != null) gears[i].Rotate(0f, (i % 2 == 0 ? 90f : -120f) * Time.deltaTime, 0f, Space.Self);
    }
}

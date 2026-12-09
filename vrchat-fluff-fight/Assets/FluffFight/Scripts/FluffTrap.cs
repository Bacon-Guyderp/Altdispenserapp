using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The Trial Room. Push a Fluffy into the chair and the straps snap shut, the TV crackles on and a
/// spinning saw blade on a pendulum starts swinging, lower with every pass. To save it, press the
/// four coloured buttons round the room in the right order. The TV shows the order, but as colour
/// words printed in the wrong colours: trust the ink, not the word. A wrong button drops the blade
/// faster. Run out of time and, well.
///
/// State, code, progress and deadline are synced (anyone can press the buttons); the Fluffy's owner
/// does the holding, hurting and letting go.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffTrap : UdonSharpBehaviour
{
    public const int Waiting = 0, Running = 1, Saved = 2, Dead = 3;

    public FluffyTarget[] fluffies;
    public Transform zone;
    public Vector3 zoneHalf = new Vector3(0.7f, 0.8f, 0.7f);
    public Transform seat;              // where the Fluffy is held
    public Transform exitPoint;
    public Transform pendulum;          // swings on its local Z; the arm hangs down its -Y
    public Transform arm;               // slides down (local y) as the blade lowers
    public float armHigh = 0f, armLow = -1.6f;
    public Transform blade;             // spins on its local Y
    public GameObject[] straps;
    public TextMeshPro tv;
    public TextMeshPro clock;
    public AudioSource saw;             // looping
    public AudioSource sound;
    public AudioClip buzzClip, goodClip, freeClip, staticClip;
    public float seconds = 40f;
    public float penalty = 8f;
    public string[] colorNames;         // RED, BLUE, GREEN, YELLOW: same order as the buttons
    public string[] colorHex;           // ink colours for those

    [UdonSynced] public int state;
    [UdonSynced] public int code;       // four digits 0-3, button index, first in the lowest 2 bits
    [UdonSynced] public int lie;        // which word is printed for each step (2 bits each)
    [UdonSynced] public int progress;
    [UdonSynced] public int startMs, endMs, doneMs;

    private FluffyTarget _victim;
    private int _seenState = -1;
    private float _tick, _swing;

    void Start() { Apply(); }

    private int Now() { return Networking.GetServerTimeInMilliseconds(); }

    private int Digit(int packed, int i) { return (packed >> (i * 2)) & 3; }

    private void Take()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && !Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
    }

    private void Begin()
    {
        Take();
        code = 0;
        lie = 0;
        for (int i = 0; i < 4; i++)
        {
            int d = Random.Range(0, 4);
            int w = (d + Random.Range(1, 4)) % 4;      // the printed word is never the real colour
            code |= d << (i * 2);
            lie |= w << (i * 2);
        }
        progress = 0;
        startMs = Now();
        endMs = startMs + (int)(seconds * 1000f);
        state = Running;
        RequestSerialization();
        Apply();
    }

    public void Press0() { Press(0); }
    public void Press1() { Press(1); }
    public void Press2() { Press(2); }
    public void Press3() { Press(3); }

    private void Press(int b)
    {
        if (state != Running) return;
        Take();
        if (Digit(code, progress) == b)
        {
            progress++;
            if (sound != null && goodClip != null) sound.PlayOneShot(goodClip);
            if (progress >= 4) { state = Saved; doneMs = Now(); }
        }
        else
        {
            endMs -= (int)(penalty * 1000f);   // wrong: the blade drops
            if (sound != null && buzzClip != null) sound.PlayOneShot(buzzClip);
        }
        RequestSerialization();
        Apply();
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (state == _seenState) return;
        _seenState = state;
        if (straps != null) for (int i = 0; i < straps.Length; i++) if (straps[i] != null) straps[i].SetActive(state == Running || state == Dead);
        if (saw != null)
        {
            if (state == Running && !saw.isPlaying) saw.Play();
            if (state != Running && saw.isPlaying) saw.Stop();
        }
        if (state == Running && sound != null && staticClip != null) sound.PlayOneShot(staticClip, 0.6f);
        if (state == Saved && sound != null && freeClip != null) sound.PlayOneShot(freeClip);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        int now = Now();
        float left = state == Running ? Mathf.Max(0f, (endMs - now) / 1000f) : 0f;
        float lowered = state == Running ? Mathf.Clamp01(1f - left / seconds) : state == Dead ? 1f : 0f;

        // the pendulum: swings wider and lower as time runs out; the blade always spins while it runs
        _swing += dt * 2.4f;
        float amp = state == Running ? Mathf.Lerp(12f, 40f, lowered) : state == Dead ? 8f : 0f;
        if (pendulum != null) pendulum.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_swing) * amp);
        if (arm != null)
        {
            Vector3 p = arm.localPosition;
            float want = Mathf.Lerp(armHigh, armLow, lowered);
            p.y = Mathf.MoveTowards(p.y, want, dt * (state == Running || state == Dead ? 3f : 0.5f));
            arm.localPosition = p;
        }
        if (blade != null && (state == Running || state == Dead)) blade.Rotate(0f, 1440f * dt, 0f, Space.Self);

        if (clock != null) clock.text = state == Running ? "0:" + (left < 10f ? "0" : "") + Mathf.FloorToInt(left) : state == Saved ? "SAVED" : state == Dead ? "0:00" : "--:--";
        ShowTv(now);

        // the owner of the game ends it when time runs out, and resets the room afterwards
        if (Networking.IsOwner(gameObject))
        {
            if (state == Running && now >= endMs) { state = Dead; doneMs = now; RequestSerialization(); Apply(); }
            else if ((state == Saved || state == Dead) && now - doneMs > 8000) { state = Waiting; RequestSerialization(); Apply(); }
        }
    }

    void FixedUpdate()
    {
        if (_victim != null)
        {
            if (!Networking.IsOwner(_victim.gameObject)) { _victim = null; return; }
            if (state == Running)
            {
                if (!_victim.IsHeldByMachine()) { _victim = null; return; }   // pulled out
                float lowered = 1f - Mathf.Max(0f, (endMs - Now()) / 1000f) / seconds;
                _tick -= Time.fixedDeltaTime;
                if (lowered > 0.72f && _tick <= 0f)              // the blade's low enough to nick it
                {
                    _tick = 0.6f;
                    _victim.Damage(seat.position + Vector3.up * 0.35f, Vector3.down, 8f, 5f, FluffyTarget.KindSaw);
                }
            }
            else if (state == Dead)
            {
                FluffyTarget v = _victim;
                _victim = null;
                if (v.manager != null && !v.manager.dead)
                    v.Damage(seat.position + Vector3.up * 0.3f, Vector3.down, 20f, Mathf.Max(1f, v.manager.health), FluffyTarget.KindSaw);
                v.HoldAt(seat, 2.5f, exitPoint.forward * 1.5f);   // slumps in the chair a moment, then falls out
            }
            else if (state == Saved)
            {
                FluffyTarget v = _victim;
                _victim = null;
                v.Release(exitPoint.forward * 3f + Vector3.up * 2.5f);
                v.Say(Random.value < 0.5f ? "I'M FREE! I'M FREEEE!" : "I'll never complain about punches again.");
            }
            else _victim = null;
            return;
        }

        if (state != Waiting || fluffies == null || zone == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject) || f.IsHeldByMachine()) continue;
            if (f.manager != null && f.manager.dead) continue;
            Vector3 p = zone.InverseTransformPoint(f.transform.position);
            if (Mathf.Abs(p.x) > zoneHalf.x || Mathf.Abs(p.y) > zoneHalf.y || Mathf.Abs(p.z) > zoneHalf.z) continue;
            _victim = f;
            _tick = 0f;
            f.HoldAt(seat, 0f, Vector3.zero);
            f.Say("Where am I? Why can't I move?");
            Begin();
            return;
        }
    }

    private void ShowTv(int now)
    {
        if (tv == null) return;
        if (state == Waiting) { tv.text = "<color=#666666>NO SIGNAL</color>\n<size=55%>(seat a guest to begin)</size>"; return; }
        if (state == Saved) { tv.text = "<color=#80ff80>Well played.</color>\n<size=55%>It lives. For now.</size>"; return; }
        if (state == Dead) { tv.text = "<color=#ff3030>Time's up.</color>"; return; }
        float t = (now - startMs) / 1000f;
        if (t < 7f)
        {
            tv.text = "<size=60%>Good evening, little fluff ball.\nYou've spent your life being punched.\nNow your friends must earn your life back.\n" +
                      "<color=#ffcc44>Press the colours in order.\nTrust the ink, not the word.</color></size>";
            return;
        }
        // cycle through the four clues: the WORD is a lie, its COLOUR is the answer
        int step = Mathf.FloorToInt((t - 7f) / 1.6f) % 5;
        if (step == 4) { tv.text = "<size=60%>...again.</size>"; return; }
        int real = Digit(code, step), word = Digit(lie, step);
        string done = step < progress ? "<size=50%><color=#80ff80>(done)</color></size>\n" : "\n";
        tv.text = done + "<size=50%>" + (step + 1) + ".</size> <b><color=#" + colorHex[real] + ">" + colorNames[word] + "</color></b>";
    }
}

using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// STOP &amp; GO: a deadly game of red light, green light. Get the Fluffys across the field to the
/// finish line before time runs out: carry them, throw them, kick them. On GREEN the Watcher turns
/// its back and plays a little tune; on RED it spins round, and any Fluffy (or player) still moving
/// on the field gets shot by the turrets. Fluffys still on the field when time runs out are shot too.
///
/// Phases run on absolute server times, so whoever owns the game object can keep it going. Each
/// Fluffy's owner checks it for movement; each player checks themselves. Shots and the score are
/// synced through this object.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffStopGo : UdonSharpBehaviour
{
    public const int Idle = 0, Countdown = 1, Green = 2, Red = 3, Over = 4;

    public FluffyTarget[] fluffies;
    public Transform field;             // local +Z runs from the start line towards the finish
    public Vector3 fieldHalf = new Vector3(10f, 6f, 24f);
    public float finishZ = 20f;         // field local z of the finish line
    public Transform startSpot;         // where eliminated players are sent back to
    public Transform watcherHead;       // turns round its local Y: 180 = back to the field (GREEN), 0 = watching (RED)
    public GameObject eyeGlow;
    public GameObject redLight, greenLight;
    public Transform[] muzzles;         // turrets fire from these
    public LineRenderer[] tracers;
    public AudioSource sound;
    public AudioSource tune;            // plays the green-light song
    public AudioClip shotClip, buzzClip, startClip;
    public TextMeshPro board;
    public float gameSeconds = 60f;
    public float grace = 0.6f;          // the Watcher is still turning round at the start of RED
    public float moveLimit = 0.35f;     // m/s: faster than this on RED and you're out
    public float playerLimit = 0.7f;

    [UdonSynced] public int phase;
    [UdonSynced] public int phaseStartMs, phaseEndMs, gameEndMs;
    [UdonSynced] public int madeIt, eliminated;
    [UdonSynced] public int shotSeq;
    [UdonSynced] public Vector3 shotPos;

    private int _seenPhase = -1, _seenShot;
    private bool[] _done;               // finished or shot this game (only meaningful for my Fluffys)
    private Vector3[] _lastPos;
    private bool _meOut;
    private float _head, _tracerT;
    private int _gameId, _seenGame;

    void Start()
    {
        int n = fluffies != null ? fluffies.Length : 0;
        _done = new bool[n];
        _lastPos = new Vector3[n];
        _seenShot = shotSeq;
        Apply();
    }

    private int Now() { return Networking.GetServerTimeInMilliseconds(); }

    // ---------------------------------------------------------------- the owner runs the clock

    public void StartGame()
    {
        if (phase == Countdown || phase == Green || phase == Red) return;
        TakeOwnership();
        int now = Now();
        madeIt = 0;
        eliminated = 0;
        SetPhase(Countdown, now, now + 3000);
        gameEndMs = now + 3000 + (int)(gameSeconds * 1000f);
    }

    private void TakeOwnership()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && !Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
    }

    private void SetPhase(int p, int start, int end)
    {
        phase = p;
        phaseStartMs = start;
        phaseEndMs = end;
        RequestSerialization();
        Apply();
    }

    private void Advance()
    {
        int now = Now();
        if (phase == Countdown || phase == Red)
        {
            if (now >= gameEndMs) { SetPhase(Over, now, now); return; }
            SetPhase(Green, now, Mathf.Min(gameEndMs, now + Random.Range(2500, 6000)));
        }
        else if (phase == Green)
        {
            if (now >= gameEndMs) { SetPhase(Over, now, now); return; }
            SetPhase(Red, now, Mathf.Min(gameEndMs, now + Random.Range(2500, 4500)));
        }
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (phase != _seenPhase)
        {
            if (phase == Countdown) { _gameId++; if (sound != null && startClip != null) sound.PlayOneShot(startClip); }
            if (phase == Red && sound != null && buzzClip != null) sound.PlayOneShot(buzzClip);
            if (tune != null)
            {
                if (phase == Green) { tune.Stop(); tune.Play(); }
                else tune.Stop();
            }
            _seenPhase = phase;
        }
        if (redLight != null) redLight.SetActive(phase == Red || phase == Over);
        if (greenLight != null) greenLight.SetActive(phase == Green);
        if (eyeGlow != null) eyeGlow.SetActive(phase == Red);
        if (shotSeq != _seenShot)
        {
            _seenShot = shotSeq;
            Fire(shotPos);
        }
    }

    // ---------------------------------------------------------------- every frame

    void Update()
    {
        float dt = Time.deltaTime;
        int now = Now();
        if (Networking.IsOwner(gameObject) && (phase == Countdown || phase == Green || phase == Red) && now >= phaseEndMs) Advance();

        // the Watcher's head: back turned on GREEN, swings round fast for RED
        float want = phase == Green || phase == Countdown ? 180f : 0f;
        _head = Mathf.MoveTowards(_head, want, dt * (want < _head ? 500f : 250f));
        if (watcherHead != null) watcherHead.localRotation = Quaternion.Euler(0f, _head, 0f);

        _tracerT -= dt;
        if (_tracerT <= 0f && tracers != null)
            for (int i = 0; i < tracers.Length; i++) if (tracers[i] != null) tracers[i].enabled = false;

        if (_seenGame != _gameId)
        {
            _seenGame = _gameId;
            for (int i = 0; i < _done.Length; i++) _done[i] = false;
            _meOut = false;
        }

        bool watching = phase == Red && (now - phaseStartMs) / 1000f > grace;
        CheckFluffies(watching, phase == Over && now - phaseStartMs < 2000, dt);
        CheckMe(watching);
        ShowBoard(now);
    }

    private const float OffField = -99999f;

    /// <summary>How far along the field (local z) a point is, or OffField if it isn't on the field.</summary>
    private float FieldZ(Vector3 world)
    {
        Vector3 p = field.InverseTransformPoint(world);
        bool on = Mathf.Abs(p.x) <= fieldHalf.x && p.y <= fieldHalf.y && p.y > -2f && Mathf.Abs(p.z) <= fieldHalf.z;
        return on ? p.z : OffField;
    }

    private void CheckFluffies(bool watching, bool timeUp, float dt)
    {
        if (fluffies == null || field == null) return;
        bool live = phase == Green || phase == Red || timeUp;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null) continue;
            Vector3 pos = f.transform.position;
            float speed = dt > 0f ? (pos - _lastPos[i]).magnitude / dt : 0f;
            _lastPos[i] = pos;
            if (!live || _done[i] || !Networking.IsOwner(f.gameObject) || f.IsHeldByMachine()) continue;
            if (f.manager != null && f.manager.dead) continue;
            float z = FieldZ(pos);
            if (z == OffField) continue;
            if (z >= finishZ && !timeUp)
            {
                _done[i] = true;
                f.Say(Random.value < 0.5f ? "I MADE IT! I'M ALIVE!" : "Is it over? Can I go home?");
                Score(1, 0, Vector3.zero, false);
                continue;
            }
            if (timeUp || (watching && speed > moveLimit && speed < 60f))
            {
                _done[i] = true;
                f.Damage(pos, Vector3.down, 12f, Mathf.Max(1f, f.manager != null ? f.manager.health : 999f), FluffyTarget.KindOut);
                Score(0, 1, pos + Vector3.up * 0.2f, true);
            }
        }
    }

    private void CheckMe(bool watching)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || field == null || !watching || _meOut) return;
        float z = FieldZ(me.GetPosition());
        if (z == OffField || z >= finishZ) return;
        Vector3 v = me.GetVelocity();
        v.y = 0f;
        if (v.magnitude <= playerLimit) return;
        _meOut = true;
        Score(0, 0, me.GetPosition() + Vector3.up * 1.2f, true);
        me.SetVelocity(-field.forward * 8f + Vector3.up * 5f);
        SendCustomEventDelayedSeconds(nameof(SendMeBack), 1.2f);
    }

    public void SendMeBack()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && startSpot != null) me.TeleportTo(startSpot.position, startSpot.rotation);
        _meOut = false;
    }

    private void Score(int made, int out_, Vector3 at, bool shot)
    {
        TakeOwnership();
        madeIt += made;
        eliminated += out_;
        if (shot)
        {
            shotSeq++;
            shotPos = at;
            _seenShot = shotSeq;
            Fire(at);
        }
        RequestSerialization();
    }

    /// <summary>Every turret fires at the spot (everyone sees and hears it).</summary>
    private void Fire(Vector3 at)
    {
        if (sound != null && shotClip != null) sound.PlayOneShot(shotClip);
        if (tracers == null || muzzles == null) return;
        for (int i = 0; i < tracers.Length && i < muzzles.Length; i++)
        {
            if (tracers[i] == null || muzzles[i] == null) continue;
            tracers[i].SetPosition(0, muzzles[i].position);
            tracers[i].SetPosition(1, at);
            tracers[i].enabled = true;
        }
        _tracerT = 0.12f;
    }

    private void ShowBoard(int now)
    {
        if (board == null) return;
        string top;
        if (phase == Idle) top = "<color=#ffffff>PRESS START</color>";
        else if (phase == Countdown) top = "<color=#ffd040>GET READY... " + Mathf.CeilToInt((phaseEndMs - now) / 1000f) + "</color>";
        else if (phase == Green) top = "<color=#40ff60>GREEN - GO!</color>";
        else if (phase == Red) top = "<color=#ff3030>RED - FREEZE!</color>";
        else top = "<color=#ff8040>GAME OVER</color>";
        int left = Mathf.Max(0, (gameEndMs - now) / 1000);
        string time = phase == Green || phase == Red ? "   " + left / 60 + ":" + (left % 60 < 10 ? "0" : "") + left % 60 : "";
        board.text = "<b>" + top + time + "</b>\n<size=60%>MADE IT: " + madeIt + "    ELIMINATED: " + eliminated + "</size>";
    }
}

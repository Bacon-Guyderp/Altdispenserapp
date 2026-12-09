using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The Wheel of Misfortune, on the casino stage. Push a Fluffy against the wheel and it gets
/// strapped on; hit SPIN. The wheel whirls round (with the Fluffy on it), slows, and whatever is
/// under the pointer at the top happens to the Fluffy: spikes, a zap, fire, a launch, the shredder,
/// a free pass, spin again... or the jackpot, which isn't the good kind.
///
/// The spin is synced as start angle, target angle and start time, so everyone sees the same spin
/// and the same result. The strapped Fluffy's owner does the punishing.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffWheel : UdonSharpBehaviour
{
    public const int Free = 0, Spikes = 1, Launch = 2, Zap = 3, Burn = 4, Again = 5, Shred = 6, Jackpot = 7;

    public FluffyTarget[] fluffies;
    public Transform wheel;             // turns round its local Z
    public Transform strap;             // child of the wheel: where the Fluffy is held
    public Transform zone;
    public Vector3 zoneHalf = new Vector3(1.6f, 1.6f, 0.9f);
    public int[] outcomes;              // per segment, from the top going round with the wheel's rotation
    public string[] names;
    public float spinSeconds = 6f;
    public TextMeshPro board;
    public AudioSource sound;
    public AudioClip tickClip, buzzClip, zapClip, fireClip, winClip, launchClip;
    public ParticleSystem sparks, flames, confetti;

    [UdonSynced] public float startAngle, targetAngle;
    [UdonSynced] public int startMs, spinId;

    private int _resolved;
    private FluffyTarget _strapped;
    private float _lastAngle;
    private int _lastSeg = -1;

    void Start()
    {
        _resolved = spinId;
        Show("STRAP A FLUFFY TO THE WHEEL\n<size=70%>then press SPIN</size>");
    }

    private float Elapsed() { return (Networking.GetServerTimeInMilliseconds() - startMs) / 1000f; }
    private bool Spinning() { return spinId > 0 && Elapsed() < spinSeconds; }

    private float Angle()
    {
        if (spinId == 0) return 0f;
        float t = Mathf.Clamp01(Elapsed() / spinSeconds);
        float e = 1f - (1f - t) * (1f - t) * (1f - t);
        return startAngle + (targetAngle - startAngle) * e;
    }

    private int Segment(float angle)
    {
        int n = outcomes.Length;
        float a = Mathf.Repeat(-angle, 360f);
        return Mathf.RoundToInt(a / (360f / n)) % n;
    }

    public void Spin()
    {
        if (Spinning()) return;
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        startAngle = Mathf.Repeat(Angle(), 360f);
        targetAngle = startAngle + 360f * Random.Range(4, 7) + Random.Range(0f, 360f);
        startMs = Networking.GetServerTimeInMilliseconds();
        spinId++;
        RequestSerialization();
        Show("SPINNING...");
    }

    public override void OnDeserialization()
    {
        if (Spinning()) Show("SPINNING...");
    }

    void Update()
    {
        if (wheel == null || outcomes == null || outcomes.Length == 0) return;
        float a = Angle();
        wheel.localRotation = Quaternion.Euler(0f, 0f, a);
        int seg = Segment(a);
        if (seg != _lastSeg && Spinning() && sound != null && tickClip != null) sound.PlayOneShot(tickClip, 0.6f);
        _lastSeg = seg;
        if (spinId != _resolved && !Spinning())
        {
            _resolved = spinId;
            Resolve(seg);
        }
    }

    void FixedUpdate()
    {
        if (_strapped != null)
        {
            if (!Networking.IsOwner(_strapped.gameObject) || !_strapped.IsHeldByMachine()) _strapped = null;   // someone took it
            return;
        }
        if (Spinning() || fluffies == null || zone == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject) || f.IsHeldByMachine()) continue;
            Vector3 p = zone.InverseTransformPoint(f.transform.position);
            if (Mathf.Abs(p.x) > zoneHalf.x || Mathf.Abs(p.y) > zoneHalf.y || Mathf.Abs(p.z) > zoneHalf.z) continue;
            _strapped = f;
            f.HoldAt(strap, 0f, Vector3.zero);
            f.Say(Random.value < 0.5f ? "Ooh, a game show!" : "What does the wheel do?");
            return;
        }
    }

    /// <summary>Runs on every client when a spin ends (same result everywhere).</summary>
    private void Resolve(int seg)
    {
        int o = outcomes[seg];
        string label = names != null && seg < names.Length ? names[seg] : "";
        Vector3 at = strap != null ? strap.position : wheel.position;
        if (o == Free) { Show("<color=#80ff80>" + label + "!</color>\n<size=70%>Lucky Fluffy. This time.</size>"); Play(winClip); Burst(confetti, at, 80); }
        else if (o == Again) { Show("<color=#ffd040>" + label + "!</color>"); Play(buzzClip); }
        else if (o == Jackpot) { Show("<color=#ff3030>JACKPOT!</color>\n<size=70%>(for the house)</size>"); Play(zapClip); Burst(sparks, at, 120); Burst(flames, at, 80); }
        else
        {
            Show("<color=#ff6040>" + label + "!</color>");
            if (o == Zap) { Play(zapClip); Burst(sparks, at, 80); }
            else if (o == Burn) { Play(fireClip); Burst(flames, at, 90); }
            else if (o == Launch) Play(launchClip);
            else Play(buzzClip);
        }

        FluffyTarget f = _strapped;
        if (f == null || !Networking.IsOwner(f.gameObject)) return;
        Vector3 off = -wheel.forward;     // out from the face of the wheel
        if (o == Again)
        {
            f.Say("AGAIN?!");
            SendCustomEventDelayedSeconds(nameof(Spin), 1.5f);
            return;
        }
        _strapped = null;
        if (o == Free) { f.Release(off * 3f + Vector3.up * 3f); f.Say("I WON! I WON!"); return; }
        if (o == Spikes) f.Damage(at, off, 12f, 60f, FluffyTarget.KindSpike);
        else if (o == Zap) f.Damage(at, off, 10f, 45f, FluffyTarget.KindZap);
        else if (o == Burn) f.Damage(at, off, 10f, 55f, FluffyTarget.KindBurn);
        else if (o == Shred) f.Damage(at, off, 14f, 80f, FluffyTarget.KindShred);
        else if (o == Jackpot && f.manager != null) f.Damage(at, off, 14f, Mathf.Max(1f, f.manager.health), FluffyTarget.KindZap);
        if (o == Launch)
        {
            f.Damage(at, off, 8f, 10f, FluffyTarget.KindLaunch);
            f.Release(off * 8f + Vector3.up * 20f);
        }
        else f.Release(off * 2f + Vector3.up * 1.5f);
    }

    private void Play(AudioClip c) { if (sound != null && c != null) sound.PlayOneShot(c); }

    private void Burst(ParticleSystem ps, Vector3 at, int n)
    {
        if (ps == null) return;
        ps.transform.position = at;
        ps.Emit(n);
    }

    private void Show(string text) { if (board != null) board.text = text; }
}

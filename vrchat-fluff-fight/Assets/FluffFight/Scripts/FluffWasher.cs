using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// One industrial washer or tumble dryer in the laundromat. Shove a Fluffy into the open door
/// (carry it in, drop it in or throw it in) and the door slams, the drum turns and the cycle runs:
/// tumbling it round and round and hurting it the whole time. A washer fills with water that slowly
/// turns pink and finishes with a fast spin; a dryer glows hot and puffs fluff out of its vent. Then
/// it dings, the door pops open and the Fluffy is flung out.
///
/// The caught Fluffy's owner runs the cycle and syncs "running"; everyone animates from that.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffWasher : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public bool dryer;
    public string label = "WASHER";
    public Transform zone;              // in front of / inside the door; local box zoneHalf
    public Vector3 zoneHalf = new Vector3(0.8f, 0.8f, 0.6f);
    public Transform drum;              // turns round its local Z
    public Transform holdPoint;         // child of the drum, off the axis: the Fluffy goes round with it
    public Transform door;              // hinge: closed at doorClosed, open at doorOpen (local Y angle)
    public float doorOpen = 100f;
    public Transform exitPoint;         // forward = the way it's flung out
    public float cycleSeconds = 9f;
    public float tickSeconds = 0.5f;
    public float damagePerTick = 6f;
    public float exitSpeed = 5f;
    public AudioSource motor;           // looping cycle sound
    public AudioSource chime;
    public AudioClip dingClip;
    public Renderer water;              // washer: the water (its colour drifts to pink); dryer: the hot glow
    public ParticleSystem suds;         // washer: bubbles; dryer: fluff out of the vent
    public GameObject runLight;
    public TextMeshPro display;
    public string[] inLines, outLines;

    [UdonSynced] public bool running;

    private FluffyTarget _fluffy;       // the one inside (owner only)
    private float _t, _tick, _since, _spin, _doorAngle;
    private bool _was;
    private Material _waterMat;
    private float _hurt;                // how pink the water is

    void Start()
    {
        if (water != null) _waterMat = water.material;
        _doorAngle = doorOpen;
        Apply();
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (running != _was)
        {
            _was = running;
            _since = 0f;
            if (running) _hurt = 0f;
            else if (chime != null && dingClip != null) chime.PlayOneShot(dingClip);
        }
        if (runLight != null) runLight.SetActive(running);
        if (water != null) water.gameObject.SetActive(running);
        if (motor != null)
        {
            if (running && !motor.isPlaying) motor.Play();
            if (!running && motor.isPlaying) motor.Stop();
        }
        if (suds != null)
        {
            if (running) suds.Play();
            else suds.Stop();
        }
    }

    private void SetRunning(bool on)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        running = on;
        RequestSerialization();
        Apply();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _since += dt;

        // the drum: a slow tumble, and for a washer a fast spin at the end
        float speed = 0f;
        if (running)
        {
            speed = dryer ? 170f : 110f;
            if (!dryer && _since > cycleSeconds - 2.5f) speed = 720f;
        }
        _spin = Mathf.MoveTowards(_spin, speed, dt * 400f);
        if (drum != null) drum.Rotate(0f, 0f, _spin * dt, Space.Self);

        // the door slams shut while it runs
        _doorAngle = Mathf.MoveTowards(_doorAngle, running ? 0f : doorOpen, dt * (running ? 600f : 160f));
        if (door != null) door.localRotation = Quaternion.Euler(0f, _doorAngle, 0f);

        if (running && _waterMat != null)
        {
            _hurt = Mathf.Min(1f, _hurt + dt / cycleSeconds);
            Color c = dryer ? Color.Lerp(new Color(1f, 0.55f, 0.15f, 0.5f), new Color(1f, 0.3f, 0.1f, 0.6f), 0.5f + 0.5f * Mathf.Sin(_since * 6f))
                            : Color.Lerp(new Color(0.45f, 0.7f, 1f, 0.55f), new Color(1f, 0.35f, 0.45f, 0.65f), _hurt);
            _waterMat.SetColor("_Color", c);
        }

        if (display != null)
        {
            if (running)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(cycleSeconds - _since));
                display.text = label + "\n<color=#ffcc44>" + (dryer ? "DRYING" : (_since > cycleSeconds - 2.5f ? "SPIN" : "WASHING")) + "  0:0" + left + "</color>";
            }
            else display.text = label + "\n<color=#66ff88>" + (_since < 4f ? "DONE!" : "SHOVE ONE IN") + "</color>";
        }
    }

    void FixedUpdate()
    {
        if (running && _fluffy != null)
        {
            if (!Networking.IsOwner(_fluffy.gameObject) || !_fluffy.IsHeldByMachine()) { _fluffy = null; SetRunning(false); return; }   // someone pulled it out
            _t += Time.fixedDeltaTime;
            _tick -= Time.fixedDeltaTime;
            if (_tick <= 0f)
            {
                _tick = tickSeconds;
                float dmg = damagePerTick * (!dryer && _t > cycleSeconds - 2.5f ? 2f : 1f);   // the spin is the worst bit
                _fluffy.Damage(holdPoint.position, Random.onUnitSphere, 6f, dmg, dryer ? FluffyTarget.KindDry : FluffyTarget.KindWash);
            }
            if (_t >= cycleSeconds)
            {
                FluffyTarget done = _fluffy;
                _fluffy = null;
                SetRunning(false);
                done.SummonTo(exitPoint.position);
                done.Release(exitPoint.forward * exitSpeed + Vector3.up * 2f);
                if (outLines != null && outLines.Length > 0 && (done.manager == null || !done.manager.dead))
                    done.Say(outLines[Random.Range(0, outLines.Length)]);
            }
            return;
        }

        if (running || fluffies == null || zone == null) return;   // busy (someone else's Fluffy is in it)
        if (_since < 1.5f) return;                                 // just let one out: don't swallow it straight back up
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject) || f.IsHeldByMachine()) continue;   // holding it is fine: that's shoving
            Vector3 p = zone.InverseTransformPoint(f.transform.position);
            if (Mathf.Abs(p.x) > zoneHalf.x || Mathf.Abs(p.y) > zoneHalf.y || Mathf.Abs(p.z) > zoneHalf.z) continue;
            _fluffy = f;
            _t = 0f;
            _tick = 0.6f;
            f.HoldAt(holdPoint, 0f, Vector3.zero);
            if (inLines != null && inLines.Length > 0) f.Say(inLines[Random.Range(0, inLines.Length)]);
            SetRunning(true);
            return;
        }
    }
}

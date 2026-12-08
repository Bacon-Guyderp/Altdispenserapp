using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The industrial shredder. Anyone can switch it on or off (synced). While it runs, a Fluffy
/// landing in the hopper gets caught: wedged in the rollers, shaken and chewed for a few
/// seconds of heavy damage, then spat out of the chute at the bottom. One at a time: others
/// wait on the rollers for their turn. Driven by the caught Fluffy's owner.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffShredder : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform zone;              // hopper inside; Fluffy is caught within zoneHalf of it (local axes)
    public Vector3 zoneHalf = new Vector3(1.4f, 1.2f, 1.4f);
    public Transform grindPoint;        // where Fluffy is held while being shredded
    public Transform exitPoint;         // forward = the way it's spat out
    public Transform rollerA, rollerB;  // spin about their local Y (the cylinder axis)
    public AudioSource motor;           // looping
    public GameObject onLight;
    public float grindSeconds = 3.5f;
    public float damagePerTick = 9f;
    public float exitSpeed = 7f;

    [UdonSynced] public bool on;

    private float _speed;
    private bool _grinding;
    private FluffyTarget fluffy;        // the one being shredded
    private float _t, _tick;
    private Vector3 _grindHome;

    void Start()
    {
        if (grindPoint != null) _grindHome = grindPoint.localPosition;
        Apply();
    }

    public void Toggle()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        on = !on;
        RequestSerialization();
        Apply();
    }

    public override void OnDeserialization() { Apply(); }

    private void Apply()
    {
        if (onLight != null) onLight.SetActive(on);
        if (motor != null)
        {
            if (on && !motor.isPlaying) motor.Play();
            if (!on) motor.Stop();
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _speed = Mathf.MoveTowards(_speed, on ? 1f : 0f, dt * (on ? 0.7f : 0.35f));
        float deg = 400f * _speed * dt;
        if (rollerA != null) rollerA.Rotate(0f, deg, 0f, Space.Self);
        if (rollerB != null) rollerB.Rotate(0f, -deg, 0f, Space.Self);
        if (motor != null) motor.pitch = 0.35f + 0.3f * _speed;
        if (_grinding && grindPoint != null)
            grindPoint.localPosition = _grindHome + Random.insideUnitSphere * 0.07f;   // rattle it about
    }

    void FixedUpdate()
    {
        if (_grinding)
        {
            if (fluffy == null || !Networking.IsOwner(fluffy.gameObject)) { StopGrinding(); return; }   // someone else took the ball
            _t += Time.fixedDeltaTime;
            _tick -= Time.fixedDeltaTime;
            if (_tick <= 0f)
            {
                _tick = 0.18f;
                fluffy.Damage(grindPoint.position + Vector3.up * 0.3f, Vector3.down, 9f, damagePerTick, FluffyTarget.KindShred);
            }
            if (_t >= grindSeconds)
            {
                FluffyTarget done = fluffy;
                StopGrinding();
                done.SummonTo(exitPoint.position);
                done.Release(exitPoint.forward * exitSpeed);
                done.Say(Random.value < 0.5f ? "...I'm okay!" : "I can't feel my fluff");
            }
            return;
        }

        if (_speed < 0.5f || fluffies == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject) || f.IsHeld() || f.IsHeldByMachine()) continue;
            Vector3 p = zone.InverseTransformPoint(f.transform.position);
            if (Mathf.Abs(p.x) > zoneHalf.x || Mathf.Abs(p.y) > zoneHalf.y || Mathf.Abs(p.z) > zoneHalf.z) continue;
            fluffy = f;
            _grinding = true;
            _t = 0f;
            _tick = 0f;
            f.HoldAt(grindPoint, 0f, Vector3.zero);
            f.Say("NO NO NO NO NO!");
            return;
        }
    }

    private void StopGrinding()
    {
        if (!_grinding) return;
        _grinding = false;
        if (grindPoint != null) grindPoint.localPosition = _grindHome;
    }
}

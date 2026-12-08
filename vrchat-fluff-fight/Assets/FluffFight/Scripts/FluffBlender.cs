using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The giant blender. Anyone can switch it on or off (synced). While it runs, the blades spin,
/// the motor roars, and every Fluffy in the jar is whirled around by its owner and takes damage
/// several times a second.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffBlender : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform jarBottom;         // centre of the jar floor
    public float jarRadius = 2.2f;
    public float jarHeight = 5f;
    public Transform blades;
    public AudioSource motor;           // looping
    public GameObject onLight;
    public float swirl = 30f;
    public float damagePerTick = 7f;

    [UdonSynced] public bool on;

    private float _speed;               // blade speed 0..1, spins up and down
    private float[] _tick;

    void Start()
    {
        _tick = new float[fluffies != null ? fluffies.Length : 0];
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
        _speed = Mathf.MoveTowards(_speed, on ? 1f : 0f, Time.deltaTime * (on ? 0.8f : 0.4f));
        if (blades != null) blades.Rotate(0f, 1500f * _speed * Time.deltaTime, 0f, Space.Self);
        if (motor != null) motor.pitch = 0.6f + 0.5f * _speed;
    }

    void FixedUpdate()
    {
        if (_speed < 0.2f || fluffies == null) return;
        for (int i = 0; i < fluffies.Length; i++) Blend(i, fluffies[i]);
    }

    private void Blend(int i, FluffyTarget fluffy)
    {
        if (fluffy == null || !Networking.IsOwner(fluffy.gameObject) || fluffy.IsHeld() || fluffy.IsHeldByMachine()) return;
        Vector3 p = fluffy.transform.position - jarBottom.position;
        float flat = new Vector2(p.x, p.z).magnitude;
        if (p.y < -0.5f || p.y > jarHeight || flat > jarRadius + 0.2f) return;

        Rigidbody rb = fluffy.body;
        Vector3 radial = flat > 0.01f ? new Vector3(p.x, 0f, p.z) / flat : Vector3.forward;
        Vector3 tangent = Vector3.Cross(Vector3.up, radial);
        float near = 1f - Mathf.Clamp01(p.y / jarHeight);         // fiercest down by the blades
        Vector3 force = tangent * swirl * _speed
                      + Vector3.up * (4f + 10f * near) * _speed
                      - radial * 4f
                      + Random.insideUnitSphere * 12f * _speed;
        rb.AddForce(force, ForceMode.Acceleration);
        rb.AddTorque(Random.insideUnitSphere * 40f * _speed, ForceMode.Acceleration);

        _tick[i] -= Time.fixedDeltaTime;
        if (_tick[i] <= 0f && p.y < 2.5f)
        {
            _tick[i] = 0.3f;
            fluffy.Damage(fluffy.transform.position - radial * fluffy.radius, tangent, 6f * _speed, Mathf.Round(damagePerTick * _speed), FluffyTarget.KindBlend);
        }
    }
}

using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

/// <summary>
/// A pistol or a rocket launcher. Pull the trigger (Use) to fire. Everyone sees and hears the
/// shot (a network event); only the shooter's client decides whether it hit a Fluffy.
///
/// Pistol: instant raycast with a tracer line.
/// Rocket launcher: a rocket from a small pool flies straight, explodes on whatever it touches
/// and blasts Fluffy away if it's close. Every client flies its own copy of the rocket.
/// </summary>
// NoVariableSync, not None: a None behaviour can't send or receive network events (the shots),
// and NoVariableSync is allowed next to the gun's VRCObjectSync.
[UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
public class FluffGun : UdonSharpBehaviour
{
    public FluffyTarget[] targets;
    public Transform muzzle;            // forward = the way it shoots
    public bool rocket;
    public float cooldown = 0.25f;

    [Header("Pistol")]
    public LineRenderer tracer;
    public float range = 120f;

    [Header("Rockets")]
    public Transform[] rockets;         // pool, inactive until fired
    public float rocketSpeed = 30f;
    public float blastRadius = 4.5f;
    public ParticleSystem explosionFx;  // shared, in world space
    public AudioSource explosionAudio;  // moved to each blast
    public AudioClip explosionClip;

    [Header("Both")]
    public ParticleSystem muzzleFx;
    public AudioSource sfx;
    public AudioClip fireClip;

    private VRC_Pickup _pickup;
    private float _cool, _tracerT;
    private Vector3[] _vel;
    private float[] _life;
    private bool[] _mine;
    private int _next;
    // Player layers (9, 10) and the mirror reflection layer (18) never stop a shot.
    private int _mask = ~((1 << 9) | (1 << 10) | (1 << 18));

    void Start()
    {
        _pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        int n = rockets != null ? rockets.Length : 0;
        _vel = new Vector3[n];
        _life = new float[n];
        _mine = new bool[n];
        for (int i = 0; i < n; i++) if (rockets[i] != null) rockets[i].gameObject.SetActive(false);
        if (tracer != null) tracer.enabled = false;
    }

    public override void OnPickupUseDown()
    {
        if (_cool > 0f) return;
        _cool = cooldown;
        SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetFire));
    }

    public void NetFire()
    {
        bool mine = Networking.IsOwner(gameObject);   // the holder owns the gun
        if (sfx != null && fireClip != null) sfx.PlayOneShot(fireClip, 1f);
        if (muzzleFx != null) muzzleFx.Emit(rocket ? 25 : 10);
        if (mine && _pickup != null) _pickup.PlayHaptics();
        if (rocket) LaunchRocket(mine);
        else Shoot(mine);
    }

    private void Shoot(bool mine)
    {
        Vector3 from = muzzle.position, dir = muzzle.forward;
        Vector3 end = from + dir * range;
        RaycastHit hit;
        if (Physics.Raycast(from, dir, out hit, range, _mask, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            if (mine && targets != null && hit.collider != null)
                for (int i = 0; i < targets.Length; i++)
                    if (targets[i] != null && hit.collider.gameObject == targets[i].gameObject)
                    {
                        targets[i].LocalHit(hit.point, dir * 10f, 1.2f, FluffyTarget.KindGun);
                        break;
                    }
        }
        if (tracer != null)
        {
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, end);
            tracer.enabled = true;
            _tracerT = 0.06f;
        }
    }

    private void LaunchRocket(bool mine)
    {
        if (rockets == null || rockets.Length == 0) return;
        int i = _next;
        _next = (_next + 1) % rockets.Length;
        Transform r = rockets[i];
        if (r == null) return;
        if (r.gameObject.activeSelf) Explode(i, r.position);   // pool ran out: pop the oldest
        r.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        r.gameObject.SetActive(true);
        _vel[i] = muzzle.forward * rocketSpeed;
        _life[i] = 5f;
        _mine[i] = mine;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _cool -= dt;
        if (_tracerT > 0f)
        {
            _tracerT -= dt;
            if (_tracerT <= 0f && tracer != null) tracer.enabled = false;
        }
        if (rockets == null) return;
        for (int i = 0; i < rockets.Length; i++)
        {
            Transform r = rockets[i];
            if (r == null || !r.gameObject.activeSelf) continue;
            _vel[i] += Vector3.down * 1.5f * dt;                      // a gentle droop
            Vector3 step = _vel[i] * dt;
            RaycastHit hit;
            if (Physics.Raycast(r.position, step.normalized, out hit, step.magnitude + 0.15f, _mask, QueryTriggerInteraction.Ignore))
            {
                Explode(i, hit.point);
                continue;
            }
            r.position += step;
            r.rotation = Quaternion.LookRotation(_vel[i]);
            _life[i] -= dt;
            if (_life[i] <= 0f) Explode(i, r.position);
        }
    }

    private void Explode(int i, Vector3 at)
    {
        rockets[i].gameObject.SetActive(false);
        if (explosionFx != null)
        {
            explosionFx.transform.position = at;
            explosionFx.Emit(60);
        }
        if (explosionAudio != null && explosionClip != null)
        {
            explosionAudio.transform.position = at;
            explosionAudio.PlayOneShot(explosionClip, 1f);
        }
        if (!_mine[i] || targets == null) return;
        for (int k = 0; k < targets.Length; k++)    // blast every Fluffy in range
        {
            FluffyTarget t = targets[k];
            if (t == null) continue;
            Vector3 c = t.transform.position;
            float d = Vector3.Distance(c, at);
            if (d > blastRadius) continue;
            Vector3 dir = d > 0.01f ? (c - at) / d : Vector3.up;
            float strength = Mathf.Lerp(14f, 5f, d / blastRadius);
            t.LocalHit(c - dir * t.radius, (dir + Vector3.up * 0.6f).normalized * strength, 2.2f, FluffyTarget.KindRocket);
        }
    }
}

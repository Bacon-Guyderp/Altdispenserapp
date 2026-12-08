using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A machine that grabs Fluffy and flings it: the catapult, the cannon and the rope spinner.
/// Bring a Fluffy near and press FIRE: the nearest one in range goes. The presser takes ownership of the ball, the machine
/// holds it while it animates, then lets go at full speed. Everyone else plays the same
/// animation from the synced fire counter. The cannon can also be aimed.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffLauncher : UdonSharpBehaviour
{
    public const int Catapult = 0, Cannon = 1, Spinner = 2;

    public FluffyTarget[] fluffies;
    public int mode;
    public Transform loadPoint;         // Fluffy must be within loadRadius of this
    public float loadRadius = 3.5f;
    public Transform holdPoint;         // where Fluffy rides during the launch
    public Transform pivot;             // the moving part (catapult arm, spinner hub, cannon pitch)
    public Transform yawPivot;          // cannon only
    public Transform launchDir;         // forward = launch direction (cannon barrel, spinner aim)
    public float launchSpeed = 30f;
    public TextMeshPro status;
    public LineRenderer rope;           // spinner
    public Transform ropeAnchor;
    public ParticleSystem fx;           // cannon smoke / catapult dust
    public AudioSource sfx;
    public AudioClip fireClip, extraClip;

    [UdonSynced] public int fireSeq;
    [UdonSynced] public float yaw, pitch = 35f;
    [UdonSynced] public int fluffyIndex;

    private FluffyTarget fluffy;        // the one being launched

    private int _seenSeq;
    private bool _synced;
    private float _t = -1f;             // animation time, -1 when idle
    private bool _presser, _released, _soundDone;
    private float _angle;               // spinner hub angle
    private float _spin;                // spinner angular speed (deg/s)
    private Vector3 _prevHold, _holdVel;
    private float _statusT;
    private float _shownYaw, _shownPitch;

    void Start()
    {
        _seenSeq = fireSeq;
        _synced = Networking.IsOwner(gameObject);   // the instance master starts in sync; late joiners wait for their first update
        _shownYaw = yaw;
        _shownPitch = pitch;
        if (rope != null) rope.enabled = false;
        Rest();
        Status(mode == Cannon ? "Bring Fluffy to the cannon, aim, press FIRE" :
               mode == Spinner ? "Bring Fluffy to the pole, press SPIN" : "Put Fluffy by the bucket, press FIRE", 0f);
    }

    // ---------------------------------------------------------------- buttons

    public void Fire()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || fluffies == null) return;
        if (_t >= 0f) { Status("Wait for it...", 2f); return; }
        int pick = -1;
        float best = loadRadius;
        bool heldNear = false;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null) continue;
            float d = Vector3.Distance(f.transform.position, loadPoint.position);
            if (d > loadRadius) continue;
            if (f.IsHeldByOther() || f.IsHeldByMachine()) { heldNear = true; continue; }
            if (d <= best) { best = d; pick = i; }
        }
        if (pick < 0) { Status(heldNear ? "Someone else has that Fluffy!" : "Bring a Fluffy closer first!", 3f); return; }
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        fluffyIndex = pick;
        fireSeq++;
        _seenSeq = fireSeq;
        _synced = true;
        RequestSerialization();
        Begin(true);
    }

    public void AimLeft() { Aim(-15f, 0f); }
    public void AimRight() { Aim(15f, 0f); }
    public void AimUp() { Aim(0f, 10f); }
    public void AimDown() { Aim(0f, -10f); }

    private void Aim(float dYaw, float dPitch)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        yaw = Mathf.Clamp(yaw + dYaw, -90f, 90f);
        pitch = Mathf.Clamp(pitch + dPitch, 5f, 75f);
        _synced = true;
        RequestSerialization();
        Status("Aim: " + Mathf.RoundToInt(yaw) + "° turn, " + Mathf.RoundToInt(pitch) + "° up", 2f);
    }

    public override void OnDeserialization()
    {
        if (!_synced) { _synced = true; _seenSeq = fireSeq; return; }   // late joiner: don't replay old shots
        if (fireSeq != _seenSeq)
        {
            _seenSeq = fireSeq;
            Begin(false);
        }
    }

    // ---------------------------------------------------------------- animation

    private void Begin(bool presser)
    {
        if (fluffies == null || fluffyIndex < 0 || fluffyIndex >= fluffies.Length) return;
        fluffy = fluffies[fluffyIndex];
        if (fluffy == null) return;
        _t = 0f;
        _presser = presser;
        _released = false;
        _soundDone = false;
        _spin = 0f;
        if (presser) fluffy.HoldAt(holdPoint, 0f, Vector3.zero);
        _prevHold = holdPoint.position;
        _holdVel = Vector3.zero;
        if (mode == Catapult && sfx != null && fireClip != null) sfx.PlayOneShot(fireClip, 1f);
        if (mode == Cannon && sfx != null && extraClip != null) sfx.PlayOneShot(extraClip, 0.7f);   // fuse
        if (mode == Spinner) Status("Wheeeee!", 3f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (_statusT > 0f)
        {
            _statusT -= dt;
            if (_statusT <= 0f) Status(mode == Cannon ? "Bring Fluffy to the cannon, aim, press FIRE" :
                                       mode == Spinner ? "Bring Fluffy to the pole, press SPIN" : "Put Fluffy by the bucket, press FIRE", 0f);
        }

        if (mode == Cannon)
        {
            _shownYaw = Mathf.MoveTowards(_shownYaw, yaw, 60f * dt);
            _shownPitch = Mathf.MoveTowards(_shownPitch, pitch, 40f * dt);
            if (yawPivot != null) yawPivot.localRotation = Quaternion.Euler(0f, _shownYaw, 0f);
        }

        if (_t < 0f) { if (mode != Spinner) Rest(); UpdateRope(false); return; }
        _t += dt;
        if (mode == Catapult) AnimateCatapult();
        else if (mode == Cannon) AnimateCannon();
        else AnimateSpinner(dt);

        if (dt > 0f)
        {
            Vector3 hp = holdPoint.position;
            _holdVel = (hp - _prevHold) / dt;
            _prevHold = hp;
        }
    }

    private void Rest()
    {
        if (pivot == null) return;
        if (mode == Catapult) pivot.localRotation = Quaternion.Euler(-65f, 0f, 0f);
        else if (mode == Cannon) pivot.localRotation = Quaternion.Euler(-_shownPitch, 0f, 0f);
    }

    private void AnimateCatapult()
    {
        const float swing = 0.38f, back = 2.2f;
        float a;
        if (_t < swing) { float u = _t / swing; a = -65f + 90f * u * u; }   // accelerate forward
        else a = Mathf.Lerp(25f, -65f, Mathf.SmoothStep(0f, 1f, (_t - swing) / back));
        pivot.localRotation = Quaternion.Euler(a, 0f, 0f);
        if (!_released && a >= -30f)
        {
            _released = true;
            if (_presser) fluffy.Release(launchDir.forward * launchSpeed);
            if (fx != null) fx.Emit(20);
        }
        if (_t > swing + back) _t = -1f;
    }

    private void AnimateCannon()
    {
        const float fuse = 0.9f;
        float recoil = 0f;
        if (_t >= fuse)
        {
            if (!_released)
            {
                _released = true;
                if (sfx != null && fireClip != null) sfx.PlayOneShot(fireClip, 1f);
                if (fx != null) fx.Emit(50);
                if (_presser)
                {
                    fluffy.Release(launchDir.forward * launchSpeed);
                    fluffy.Damage(holdPoint.position, launchDir.forward, 12f, 15f, FluffyTarget.KindLaunch);
                }
            }
            float k = _t - fuse;
            recoil = Mathf.Exp(-k * 6f) * Mathf.Sin(Mathf.Min(k * 20f, Mathf.PI)) * 6f;
        }
        else if (fx != null && Random.value < 0.3f) fx.Emit(1);                    // fuse fizz
        pivot.localRotation = Quaternion.Euler(-_shownPitch - recoil, 0f, 0f);
        if (_t > fuse + 1.5f) _t = -1f;
    }

    private void AnimateSpinner(float dt)
    {
        const float spinUp = 3f, spinDown = 3f;
        float maxSpin = launchSpeed / Mathf.Max(0.5f, Vector3.Distance(holdPoint.position, pivot.position)) * Mathf.Rad2Deg;
        if (_t < spinUp) _spin = Mathf.Lerp(0f, maxSpin, _t / spinUp);
        else _spin = Mathf.MoveTowards(_spin, 0f, maxSpin / spinDown * dt);
        _angle += _spin * dt;
        pivot.localRotation = Quaternion.Euler(0f, _angle, 0f);

        if (!_released && _t >= spinUp)
        {
            // let go when the swing points where the spinner is aimed
            Vector3 v = _holdVel;
            if (Vector3.Dot(v.normalized, launchDir.forward) > 0.96f || _t > spinUp + 1.5f)
            {
                _released = true;
                if (_presser) fluffy.Release(v + Vector3.up * launchSpeed * 0.35f);
                if (sfx != null && fireClip != null) sfx.PlayOneShot(fireClip, 1f);
            }
        }
        if (!_soundDone && _t > 0.5f && sfx != null && extraClip != null) { _soundDone = true; sfx.PlayOneShot(extraClip, 0.8f); }
        UpdateRope(!_released);
        if (_t > spinUp + spinDown + 1.5f) _t = -1f;
    }

    private void UpdateRope(bool on)
    {
        if (rope == null) return;
        if (fluffy == null) on = false;
        rope.enabled = on;
        if (!on || ropeAnchor == null) return;
        rope.SetPosition(0, ropeAnchor.position);
        rope.SetPosition(1, fluffy.transform.position);
    }

    private void Status(string text, float seconds)
    {
        if (status != null) status.text = text;
        _statusT = seconds;
    }
}

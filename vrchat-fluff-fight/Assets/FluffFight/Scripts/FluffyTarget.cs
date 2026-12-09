using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// One Fluffy: a big fuzzy physics ball you can grab, throw, punch, shoot and launch. There are
/// several of them; each has its own FluffManager (health, deaths) and lives on a bed in the
/// Fluffy House, which is its home for Reset and respawn.
///
/// Inside the boxing ring it floats on a spring at punching height and stares at the nearest
/// player. Anywhere else it falls, tumbles and bounces, and hard impacts hurt (stairs, falls,
/// walls: a big enough one is a SPLAT).
///
/// Hits are found on the client that caused them: VR fists and weapons on the hitter's client,
/// thrown dodgeballs on the thrower's, impacts and hazards on the ball owner's. That client
/// takes ownership, pushes the ball and tells FluffManager, which syncs the damage and plays
/// the effects for everyone. Position is shared with VRCObjectSync on this object.
///
/// Machines (catapult, cannon, spinner, spikes) grab the ball with HoldAt: the owner then
/// drives it to follow a transform until Release flings it.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffyTarget : UdonSharpBehaviour
{
    public const int KindPunch = 0, KindBat = 1, KindBonk = 2, KindSqueak = 3, KindBall = 4, KindGlove = 5, KindClick = 6,
                     KindGun = 7, KindRocket = 8, KindImpact = 9, KindSplat = 10, KindBlend = 11, KindSpike = 12, KindLaunch = 13,
                     KindShred = 14, KindPit = 15, KindVoid = 16, KindWash = 17, KindDry = 18,
                     KindOut = 19, KindSaw = 20, KindZap = 21, KindBurn = 22;

    [Header("Links")]
    public FluffManager manager;
    public string fluffName = "Fluffy";
    public Transform home;              // its bed in the house
    public Transform ringCenter;        // the boxing ring: it floats at this height within ringRadius
    public Transform visual;            // squashed and stretched on hits
    [HideInInspector] public float stretch;        // set by the black hole: 0 = normal, 3 = a long noodle
    [HideInInspector] public Vector3 stretchDir;   // which way (towards the black hole)
    private bool _stretched;
    public Rigidbody body;
    public VRC_Pickup pickup;
    public VRCObjectSync objectSync;

    [Header("Face")]
    public Transform lidL, lidR;        // pivot at the eye centre; x rotation opens and closes
    public GameObject eyesOpen, eyesKO, mouthSmile, mouthOuch, stars;
    public Transform starSpin;

    [Header("Effects")]
    public ParticleSystem fluffFx;
    public AudioSource sfx;
    public AudioClip[] punchClips;
    public AudioClip bonkClip, squeakClip, thwackClip, deathClip, reviveClip, boingClip, splatClip, stabClip, shredClip;
    public AudioClip[] owClips;

    [Header("Death")]
    public Transform ghost;             // its little ghost, floats up out of the body when it dies
    public string[] lastWords;
    public string[] respawnLines;

    [Header("Screams")]
    public AudioSource voice;           // its own source, so screams aren't cut off by hit sounds
    public float voicePitch = 1f;       // every Fluffy sounds a bit different
    public AudioClip[] screamClips;     // big hits
    public AudioClip fallScream;        // long wail while flying or falling fast
    public AudioClip panicScream;       // in the blender or the shredder
    public AudioClip yelpClip;          // gunshots, spikes
    public float screamSpeed = 12f;     // m/s of flight that sets off the wail
    public Transform hud;               // health bar + speech bubble, follows the ball and faces you
    public Transform healthFill;
    public Renderer healthFillRenderer;
    public TextMeshPro bubble;
    public TextMeshPro popText;
    // Udon can't reach .transform / .gameObject through a TextMeshPro, so these point at the same objects
    public GameObject bubbleRoot;       // the speech bubble (bubble's parent)
    public Transform popRoot;           // popText's own transform
    public string[] lines;

    [Header("Blood (cartoon)")]
    public bool blood = true;           // local preference: FluffBoard's Blood button switches it
    public ParticleSystem bloodFx;      // red spray, world space
    public Transform[] splats;          // pool of flat puddles, recycled; they fade after a while
    public GameObject[] wounds;         // stains on the fur: more show as its health drops

    [Header("Tuning")]
    public float radius = 0.45f;
    public float ringRadius = 4.6f;     // it floats only within this distance of the ring centre
    public float ringRoam = 2.6f;       // and drifts back in when further out than this
    public float spring = 7f;
    public float damping = 2.2f;
    public float pushScale = 0.8f;      // knockback per m/s of hit speed
    public float handSpeed = 1.6f;      // m/s a VR fist must move to count as a punch
    public float impactSpeed = 7f;      // m/s an impact needs to hurt
    public float splatSpeed = 20f;

    // VR hand tracking (index 0 = left, 1 = right)
    private Vector3[] _handPrev = new Vector3[2];
    private Vector3[] _handVel = new Vector3[2];
    private bool[] _handArmed = new bool[2];
    private float[] _handCool = new float[2];
    private bool _handsReady;

    // physics (owner only)
    private bool _pending;
    private Vector3 _pendingImpulse, _pendingPoint;
    private VRCPlayerApi[] _players = new VRCPlayerApi[100];
    private Vector3 _facePos;
    private float _faceTimer;
    private float _ballCool, _impactCool;
    private float _freeUntil;           // no floating before this time (after throws and launches)
    private Vector3 _lastVel;
    private Transform _holdTarget;
    private float _holdRelease;         // Time.time to let go by itself, 0 = wait for Release
    private Vector3 _holdReleaseVel;

    // visuals
    private float _squashAmp, _squashT = 10f;
    private float _ouchT, _popT, _bubbleT, _blinkT = 3f;
    private bool _dead, _ouchShown;
    private float _lidAngle = -25f;
    private Material _fillMat;
    private float _ghostT;
    private Vector3 _ghostFrom;
    private int _voicePri;              // priority of the scream playing now (higher wins)
    private Vector3 _lastPos, _estVel;  // velocity seen on every client, from how it moves
    private float _fallCool;
    private float[] _splatLife;
    private Vector3[] _splatSize;
    private int _nextSplat, _woundsShown = -1;
    private float _dripT;
    // splats land on the world only: not players (9, 10), pickups (13) or mirrors (18)
    private int _splatMask = ~((1 << 9) | (1 << 10) | (1 << 13) | (1 << 18));

    void Start()
    {
        if (body == null) body = GetComponent<Rigidbody>();
        if (healthFillRenderer != null) _fillMat = healthFillRenderer.material;
        if (popRoot != null) popRoot.gameObject.SetActive(false);
        if (bubbleRoot != null) bubbleRoot.SetActive(false);
        _facePos = transform.position + Vector3.back * 3f;
        _handArmed[0] = true;
        _handArmed[1] = true;
        _lastPos = transform.position;
        int n = splats != null ? splats.Length : 0;
        _splatLife = new float[n];
        _splatSize = new Vector3[n];
        for (int i = 0; i < n; i++) if (splats[i] != null) splats[i].gameObject.SetActive(false);
        SetDead(false, true);
    }

    public bool IsHeld() { return pickup != null && pickup.IsHeld; }

    /// <summary>Held by someone other than the local player.</summary>
    public bool IsHeldByOther() { return IsHeld() && !Networking.IsOwner(gameObject); }

    // ---------------------------------------------------------------- finding hits (local player only)

    void Update()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        float dt = Time.deltaTime;
        if (Utilities.IsValid(me) && me.IsUserInVR() && dt > 0f)
        {
            CheckHand(me, 0, dt);
            CheckHand(me, 1, dt);
            _handsReady = true;
        }
        _ballCool -= dt;
        _impactCool -= dt;
        UpdateVisuals(me, dt);
    }

    private void CheckHand(VRCPlayerApi me, int h, float dt)
    {
        Vector3 p = me.GetTrackingData(h == 0 ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.RightHand).position;
        Vector3 raw = (p - _handPrev[h]) / dt;
        _handPrev[h] = p;
        if (!_handsReady || raw.sqrMagnitude > 25f * 25f) { _handVel[h] = Vector3.zero; return; }  // first frame or a teleport
        _handVel[h] = Vector3.Lerp(_handVel[h], raw, 0.6f);
        _handCool[h] -= dt;

        // A hand holding something (a weapon, or Fluffy itself) doesn't punch.
        if (me.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right) != null) return;
        if (IsHeld()) return;

        Vector3 toC = transform.position - p;
        float d = toC.magnitude;
        float reach = radius + 0.1f;
        if (d > reach + 0.12f) _handArmed[h] = true;
        if (d > reach || !_handArmed[h] || _handCool[h] > 0f) return;
        Vector3 v = _handVel[h];
        float speed = v.magnitude;
        if (speed < handSpeed || Vector3.Dot(v, toC) <= 0f) return;

        _handArmed[h] = false;
        _handCool[h] = 0.25f;
        LocalHit(p, v, 1f, KindPunch);
        me.PlayHapticEventInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right,
            0.12f, Mathf.Clamp01(speed / 7f), 220f);
    }

    void OnCollisionEnter(Collision col)
    {
        if (col == null) return;
        GameObject o = col.gameObject;
        if (!Utilities.IsValid(o)) return;
        float speed = col.relativeVelocity.magnitude;

        if (o.name.StartsWith("Dodgeball"))
        {
            if (_ballCool > 0f || !Networking.IsOwner(o) || speed < 2.5f) return;   // the thrower's client reports it
            _ballCool = 0.12f;
            Vector3 p = o.transform.position;
            LocalHit(p, (transform.position - p).normalized * speed, 0.85f, KindBall);
            return;
        }

        // Crashing into the world: the ball's owner reports it.
        if (!Networking.IsOwner(gameObject) || IsHeld() || _holdTarget != null || _impactCool > 0f) return;
        if (o.layer == 13) return;                            // weapons and balls (Pickup layer) don't count
        if (speed < impactSpeed) return;
        _impactCool = 0.2f;
        Vector3 dir = _lastVel.sqrMagnitude > 0.01f ? _lastVel.normalized : Vector3.down;
        float dmg = Mathf.Round(Mathf.Min((speed - impactSpeed + 1f) * 3f, 120f));
        Damage(transform.position + dir * radius, dir, speed * 0.5f, dmg, speed >= splatSpeed ? KindSplat : KindImpact);
    }

    /// <summary>Called by the local player's hands, weapons, guns and balls: push the ball and hurt it.</summary>
    public void LocalHit(Vector3 point, Vector3 velocity, float mult, int kind)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || manager == null) return;
        float speed = Mathf.Min(velocity.magnitude, 14f);
        Vector3 dir = speed > 0.01f ? velocity / velocity.magnitude : (transform.position - point).normalized;
        float power = speed * mult;
        float damage = Mathf.Round(Mathf.Clamp(power * 2.2f, 1f, 60f));

        if (!IsHeldByOther())
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
            _pending = true;
            _pendingImpulse += dir * power * pushScale;
            _pendingPoint = point;
            _freeUntil = Time.time + 0.6f;
        }
        manager.RegisterHit(point, dir, power, damage, kind);
    }

    /// <summary>Hurt it without pushing (impacts, the blender, spikes). Call on the ball owner's client.</summary>
    public void Damage(Vector3 point, Vector3 dir, float power, float damage, int kind)
    {
        if (manager != null) manager.RegisterHit(point, dir, power, damage, kind);
    }

    // ---------------------------------------------------------------- machines grabbing the ball

    /// <summary>Take the ball and make it follow <paramref name="target"/>. With releaseAfter &gt; 0 it
    /// lets go by itself after that many seconds, flying off at releaseVel.</summary>
    public void HoldAt(Transform target, float releaseAfter, Vector3 releaseVel)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (IsHeld() && Networking.IsOwner(gameObject)) pickup.Drop();
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        _holdTarget = target;
        _holdRelease = releaseAfter > 0f ? Time.time + releaseAfter : 0f;
        _holdReleaseVel = releaseVel;
        _pending = false;
        _pendingImpulse = Vector3.zero;
    }

    public bool IsHeldByMachine() { return _holdTarget != null; }

    /// <summary>Let go of a held ball and fling it.</summary>
    public void Release(Vector3 velocity)
    {
        _holdTarget = null;
        _freeUntil = Time.time + 5f;
        if (body != null && Networking.IsOwner(gameObject))
        {
            body.velocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 8f;
        }
    }

    // ---------------------------------------------------------------- physics (owner only)

    public override void OnPickup() { _holdTarget = null; _freeUntil = Time.time + 9999f; }

    /// <summary>Someone else took the ball: forget any machine hold, or it would snap back if we got it again.</summary>
    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && !player.isLocal) _holdTarget = null;
    }
    public override void OnDrop() { _freeUntil = Time.time + 2.5f; }

    void FixedUpdate()
    {
        if (body == null || !Networking.IsOwner(gameObject) || IsHeld()) return;

        if (_holdTarget != null)
        {
            body.velocity = (_holdTarget.position - body.position) / Time.fixedDeltaTime;
            body.angularVelocity *= 0.9f;
            if (_holdRelease > 0f && Time.time >= _holdRelease) Release(_holdReleaseVel);
            return;
        }

        if (_pending && !body.isKinematic)
        {
            _pending = false;
            body.AddForceAtPosition(_pendingImpulse * body.mass, _pendingPoint, ForceMode.Impulse);
            _pendingImpulse = Vector3.zero;
        }
        _lastVel = body.velocity;

        bool dead = manager != null && manager.dead;
        bool floating = false;
        Vector3 fromRing = Vector3.zero;
        if (ringCenter != null)
        {
            fromRing = body.position - ringCenter.position;
            float flat = new Vector2(fromRing.x, fromRing.z).magnitude;
            floating = !dead && Time.time >= _freeUntil && flat < ringRadius && fromRing.y < 4f && fromRing.y > -1.4f;
        }
        if (!floating)
        {
            body.AddForce(Physics.gravity, ForceMode.Acceleration);   // a normal tumbling ball
            return;
        }

        // Hover at punching height with a lazy bob, drifting back towards the middle if it strays.
        // Several Fluffys can float in the ring at once: each hovers where it is and they jostle.
        Vector3 flatOff = new Vector3(fromRing.x, 0f, fromRing.z);
        if (flatOff.magnitude > ringRoam) flatOff = flatOff.normalized * ringRoam;
        float phase = fluffName.Length * 1.7f;
        Vector3 target = ringCenter.position + flatOff + Vector3.up * (Mathf.Sin(Time.time * 1.3f + phase) * 0.05f);
        body.AddForce((target - body.position) * spring - body.velocity * damping, ForceMode.Acceleration);

        // Turn upright and towards the nearest player.
        _faceTimer -= Time.fixedDeltaTime;
        if (_faceTimer <= 0f) { _faceTimer = 0.5f; FindFacePos(); }
        Vector3 look = _facePos - body.position;
        look.y = 0f;
        if (look.sqrMagnitude < 0.01f) look = Vector3.back;
        Quaternion want = Quaternion.LookRotation(look.normalized, Vector3.up);
        Quaternion delta = want * Quaternion.Inverse(body.rotation);
        float angle = 0f;
        Vector3 axis = Vector3.zero;
        delta.ToAngleAxis(out angle, out axis);
        if (angle > 180f) angle -= 360f;
        float axisLen = axis.sqrMagnitude;   // NaN or infinite when there's nothing to turn
        if (axisLen > 0.5f && axisLen < 2f && Mathf.Abs(angle) > 0.1f)
            body.AddTorque(axis * (angle * Mathf.Deg2Rad * 9f), ForceMode.Acceleration);
        body.AddTorque(-body.angularVelocity * 2.5f, ForceMode.Acceleration);
    }

    private void FindFacePos()
    {
        _players = VRCPlayerApi.GetPlayers(_players);
        int n = VRCPlayerApi.GetPlayerCount();
        float best = 1e9f;
        for (int i = 0; i < n && i < _players.Length; i++)
        {
            VRCPlayerApi p = _players[i];
            if (!Utilities.IsValid(p)) continue;
            Vector3 hp = p.GetPosition();
            float d = (hp - body.position).sqrMagnitude;
            if (d < best) { best = d; _facePos = hp; }
        }
    }

    /// <summary>Reset button: put the ball home.</summary>
    public void SnapHome() { MoveTo(home.position, home.rotation, 0f); }

    /// <summary>Summon buttons: put the ball here (it falls from there).</summary>
    public void SummonTo(Vector3 position) { MoveTo(position, transform.rotation, 1f); }

    private void MoveTo(Vector3 position, Quaternion rotation, float freeFor)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || IsHeldByOther()) return;
        if (IsHeld()) pickup.Drop();
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        _holdTarget = null;
        _pending = false;
        _pendingImpulse = Vector3.zero;
        _freeUntil = Time.time + freeFor;
        if (body != null)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        transform.SetPositionAndRotation(position, rotation);
        if (objectSync != null) objectSync.FlagDiscontinuity();
    }

    // ---------------------------------------------------------------- effects (everyone, from FluffManager)

    public void PlayHit(Vector3 point, Vector3 dir, float power, float damage, int kind, int seq)
    {
        _squashAmp = Mathf.Clamp(power / 30f, 0.06f, 0.3f);
        _squashT = 0f;
        _ouchT = 0.55f;

        if (fluffFx != null)
        {
            fluffFx.transform.position = point;
            fluffFx.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? -dir : Vector3.up);
            int n = (int)Mathf.Clamp(6 + power * 2f, 6, 40);
            if (kind == KindSplat || kind == KindRocket) n = 70;
            if (kind == KindShred || kind == KindSaw) n = 35;
            fluffFx.Emit(n);
        }
        if (blood && (damage > 0f || _dead)) Bleed(point, dir, damage > 0f ? damage : Mathf.Max(6f, power * 1.5f), kind);   // corpses still bleed

        HitScream(kind, power, damage, seq);   // first, so a scream replaces the little "ow"

        if (sfx != null)
        {
            AudioClip c = null;
            if (kind == KindBonk) c = bonkClip;
            else if (kind == KindSqueak) c = squeakClip;
            else if (kind == KindBall) c = thwackClip;
            else if (kind == KindSplat) c = splatClip;
            else if (kind == KindSpike) c = stabClip;
            else if (kind == KindShred || kind == KindSaw) c = shredClip;
            else if (kind == KindRocket || kind == KindLaunch || kind == KindWash || kind == KindDry || kind == KindOut) c = null;   // the gun, cannon or machine makes the noise
            else if (punchClips != null && punchClips.Length > 0) c = punchClips[seq % punchClips.Length];
            if (c != null) sfx.PlayOneShot(c, Mathf.Clamp(0.45f + power / 14f, 0.45f, 1f));
            if (!_dead && (voice == null || !voice.isPlaying) && owClips != null && owClips.Length > 0 && (seq % 2 == 0 || power > 9f))
                sfx.PlayOneShot(owClips[seq % owClips.Length], 0.7f);
            if (kind == KindBall && boingClip != null && seq % 3 == 0) sfx.PlayOneShot(boingClip, 0.5f);
        }

        if (popText != null && popRoot != null)
        {
            string word = Word(kind, power, seq);
            popText.text = damage > 0f ? word + "\n<size=60%>-" + Mathf.RoundToInt(damage).ToString() + "</size>" : word;
            popRoot.position = point + Vector3.up * 0.25f;
            popRoot.gameObject.SetActive(true);
            _popT = 0.9f;
        }

        if (bubble != null && lines != null && lines.Length > 0 && !_dead && kind != KindBlend && kind != KindShred && kind != KindWash && kind != KindDry && kind != KindSaw && (seq % 3 == 1 || power > 10f))
            Say(lines[(seq * 7) % lines.Length]);
        if (!_dead && kind == KindBlend && seq % 6 == 0) Say("GET ME OUT OF HEEEERE!");
        if (!_dead && kind == KindWash && seq % 5 == 0) Say(seq % 10 == 0 ? "I CAN'T SWIM!" : "*glub glub glub*");
        if (!_dead && kind == KindDry && seq % 5 == 0) Say(seq % 10 == 0 ? "IT BURNS! IT BURNS!" : "SO DIZZY!");
        if (!_dead && kind == KindSaw && seq % 4 == 0) Say(seq % 8 == 0 ? "PLEASE! I'LL DO ANYTHING!" : "NOT THE SAW! NOT THE SAW!");
        if (!_dead && kind == KindShred && seq % 5 == 0) Say(seq % 10 == 0 ? "AAAAAAAAGH!" : "MY FLUFF! MY BEAUTIFUL FLUFF!");
    }

    // ---------------------------------------------------------------- screams

    private const int PriFall = 1, PriHit = 2, PriPanic = 3;

    private void HitScream(int kind, float power, float damage, int seq)
    {
        if (_dead) return;                                       // out cold: no screaming
        if (kind == KindBlend || kind == KindShred || kind == KindWash || kind == KindDry || kind == KindSaw)
        {
            if (voice == null || !voice.isPlaying || _voicePri < PriPanic) Scream(panicScream, PriPanic, 1f);
            return;
        }
        bool big = damage >= 15f || kind == KindZap || kind == KindBurn || kind == KindSpike || kind == KindSplat || kind == KindRocket || kind == KindLaunch;
        if (big && screamClips != null && screamClips.Length > 0)
            Scream(screamClips[seq % screamClips.Length], PriHit, Mathf.Clamp(0.7f + damage / 60f, 0.7f, 1f));
        else if ((kind == KindGun || damage >= 9f) && (seq % 2 == 0 || kind == KindGun))
            Scream(yelpClip, PriHit, 0.8f);
    }

    /// <summary>Play a scream on its voice unless a more important one is already going.</summary>
    private void Scream(AudioClip clip, int priority, float volume)
    {
        if (voice == null || clip == null) return;
        if (voice.isPlaying && priority < _voicePri) return;
        _voicePri = priority;
        voice.Stop();
        voice.clip = clip;
        voice.volume = volume;
        voice.pitch = voicePitch * Random.Range(0.95f, 1.06f);
        voice.Play();
    }

    private void UpdateScreams(float dt)
    {
        // how fast it's really moving (works on every client, whoever owns it)
        Vector3 p = transform.position;
        if (dt > 0f)
        {
            Vector3 v = (p - _lastPos) / dt;
            _estVel = v.sqrMagnitude > 45f * 45f ? Vector3.zero : Vector3.Lerp(_estVel, v, 0.3f);   // ignore teleports
        }
        _lastPos = p;
        if (voice != null && !voice.isPlaying) _voicePri = 0;
        _fallCool -= dt;
        if (_dead || voice == null) return;
        bool flying = _estVel.magnitude > screamSpeed && !IsHeld();
        if (flying && _fallCool <= 0f && !voice.isPlaying)
        {
            Scream(fallScream, PriFall, 1f);
            _fallCool = 0.5f;
            if (bubble != null && _bubbleT <= 0f) Say(_estVel.y < -screamSpeed ? "AAAAAAAAAAAAAAA!" : "WAAAAAAAAH!");
        }
        else if (!flying && _voicePri == PriFall && _estVel.magnitude < 3f) voice.Stop();   // landed (and lived)
    }

    // ---------------------------------------------------------------- blood

    private void Bleed(Vector3 point, Vector3 dir, float damage, int kind)
    {
        if (bloodFx != null)
        {
            bloodFx.transform.position = point;
            bloodFx.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? -dir : Vector3.up);
            int n = (int)Mathf.Clamp(4f + damage * 0.9f, 4f, 50f);
            if (kind == KindSplat || kind == KindRocket || kind == KindShred || kind == KindBlend || kind == KindSaw) n = 70;
            bloodFx.Emit(n);
        }
        float size = Mathf.Clamp(0.35f + damage * 0.025f, 0.35f, 1.6f);
        if (kind == KindSplat) size = 2.2f;
        RaycastHit h;
        // a puddle under it
        if (Physics.Raycast(transform.position + Vector3.down * (radius + 0.1f), Vector3.down, out h, 4f, _splatMask, QueryTriggerInteraction.Ignore)
            && h.rigidbody == null)
            PlaceSplat(h.point, h.normal, size);
        // and a splash on whatever's behind it, for big hits
        if (damage >= 12f && dir.sqrMagnitude > 0.001f)
        {
            Vector3 d = dir.normalized;
            if (Physics.Raycast(transform.position + d * (radius + 0.1f), d, out h, 3f, _splatMask, QueryTriggerInteraction.Ignore)
                && h.rigidbody == null)
                PlaceSplat(h.point, h.normal, size * 0.8f);
        }
    }

    private void PlaceSplat(Vector3 at, Vector3 normal, float size)
    {
        if (splats == null || splats.Length == 0) return;
        int i = _nextSplat;
        _nextSplat = (_nextSplat + 1) % splats.Length;
        Transform t = splats[i];
        if (t == null) return;
        t.SetPositionAndRotation(at + normal * (0.01f + 0.0015f * i),
                                 Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        _splatSize[i] = Vector3.one * size * Random.Range(0.8f, 1.2f);
        t.localScale = _splatSize[i];
        _splatLife[i] = 45f;
        t.gameObject.SetActive(true);
    }

    /// <summary>Blood button: turn the blood on or off for this player only.</summary>
    public void SetBlood(bool on)
    {
        blood = on;
        _woundsShown = -1;   // refresh the stains
        if (on || splats == null) return;
        for (int i = 0; i < splats.Length; i++) if (splats[i] != null) splats[i].gameObject.SetActive(false);
        if (bloodFx != null) bloodFx.Clear();
    }

    private void UpdateBlood(float dt)
    {
        // stains on the fur follow its health (so a reset or revive cleans it up)
        if (wounds != null && wounds.Length > 0 && manager != null)
        {
            float f = Mathf.Clamp01(manager.health / Mathf.Max(1f, manager.maxHealth));
            int show = blood ? Mathf.Clamp(Mathf.FloorToInt((1f - f) * wounds.Length * 1.25f), 0, wounds.Length) : 0;
            if (show != _woundsShown)
            {
                _woundsShown = show;
                for (int i = 0; i < wounds.Length; i++) if (wounds[i] != null) wounds[i].SetActive(i < show);
            }
        }
        // a corpse drips
        if (blood && _dead && bloodFx != null)
        {
            _dripT -= dt;
            if (_dripT <= 0f)
            {
                _dripT = 0.25f;
                bloodFx.transform.position = transform.position + Vector3.down * radius * 0.9f;
                bloodFx.transform.rotation = Quaternion.LookRotation(Vector3.down);
                bloodFx.Emit(2);
            }
        }
        // puddles fade (shrink) after a while
        if (splats == null) return;
        for (int i = 0; i < splats.Length; i++)
        {
            Transform t = splats[i];
            if (t == null || !t.gameObject.activeSelf) continue;
            _splatLife[i] -= dt;
            if (_splatLife[i] <= 0f) t.gameObject.SetActive(false);
            else if (_splatLife[i] < 3f) t.localScale = _splatSize[i] * (_splatLife[i] / 3f);
        }
    }

    private string Word(int kind, float power, int seq)
    {
        if (kind == KindBonk) return "BONK!";
        if (kind == KindSqueak) return "SQUEAK!";
        if (kind == KindBall) return "THWACK!";
        if (kind == KindGun) return "BANG!";
        if (kind == KindRocket) return "KABOOM!";
        if (kind == KindSplat) return "SPLAT!";
        if (kind == KindImpact) return seq % 2 == 0 ? "THUD!" : "CRUNCH!";
        if (kind == KindBlend) return "BZZZRT!";
        if (kind == KindSpike) return "STAB!";
        if (kind == KindLaunch) return "YEET!";
        if (kind == KindShred) return seq % 2 == 0 ? "SHRED!" : "GRRRIND!";
        if (kind == KindPit) return "GONE!";
        if (kind == KindVoid) return "SPAGHETTIFIED!";
        if (kind == KindWash) return seq % 2 == 0 ? "SPLOSH!" : "SLOSH!";
        if (kind == KindDry) return seq % 2 == 0 ? "FWUMP!" : "TUMBLE!";
        if (kind == KindOut) return "ELIMINATED!";
        if (kind == KindSaw) return seq % 2 == 0 ? "SHHRRRK!" : "SLICE!";
        if (kind == KindZap) return "ZZZAP!";
        if (kind == KindBurn) return "SIZZLE!";
        if (power > 11f) return "CRITICAL!";
        int w = seq % 5;
        return w == 0 ? "POW!" : w == 1 ? "BAM!" : w == 2 ? "WHAM!" : w == 3 ? "SMACK!" : "OOF!";
    }

    public void SetDead(bool on, bool silent)
    {
        _dead = on;
        if (eyesOpen != null) eyesOpen.SetActive(!on);
        if (eyesKO != null) eyesKO.SetActive(on);          // X eyes
        if (stars != null) stars.SetActive(false);
        _ouchShown = !on;   // force the mouth to refresh (a corpse keeps its mouth open)
        if (silent)
        {
            if (!on && ghost != null) ghost.gameObject.SetActive(false);
            return;
        }
        if (on)
        {
            // the death scene
            if (voice != null && deathClip != null)
            {
                voice.Stop();
                voice.clip = deathClip;
                voice.volume = 1f;
                voice.pitch = 1f + (voicePitch - 1f) * 0.35f;   // only a hint of its own voice: keep the death cry human
                voice.Play();
                _voicePri = 9;
            }
            else if (sfx != null && deathClip != null) sfx.PlayOneShot(deathClip, 1f);
            if (sfx != null && splatClip != null) sfx.PlayOneShot(splatClip, 0.8f);
            if (lastWords != null && lastWords.Length > 0) SayNow(lastWords[Random.Range(0, lastWords.Length)]);
            if (popText != null && popRoot != null)
            {
                popText.text = "<color=#ff2222>DEAD</color>";
                popRoot.position = transform.position + Vector3.up * 0.6f;
                popRoot.gameObject.SetActive(true);
                _popT = 1.6f;
            }
            if (blood)
            {
                if (bloodFx != null)
                {
                    bloodFx.transform.position = transform.position;
                    bloodFx.transform.rotation = Quaternion.LookRotation(Vector3.up);
                    bloodFx.Emit(150);
                }
                RaycastHit h;
                if (Physics.Raycast(transform.position + Vector3.down * (radius + 0.1f), Vector3.down, out h, 6f, _splatMask, QueryTriggerInteraction.Ignore)
                    && h.rigidbody == null)
                    PlaceSplat(h.point, h.normal, 2.6f);
            }
            if (ghost != null)
            {
                _ghostFrom = transform.position;
                ghost.position = _ghostFrom;
                ghost.localScale = Vector3.one;
                ghost.gameObject.SetActive(true);
                _ghostT = 0f;
            }
        }
        else
        {
            // a fresh one
            if (sfx != null && reviveClip != null) sfx.PlayOneShot(reviveClip, 0.8f);
            if (respawnLines != null && respawnLines.Length > 0) Say(respawnLines[Random.Range(0, respawnLines.Length)]);
            if (fluffFx != null) { fluffFx.transform.position = transform.position; fluffFx.Emit(40); }
            if (voice != null && _voicePri == 9) voice.Stop();
            if (ghost != null) ghost.gameObject.SetActive(false);
        }
    }

    private void UpdateGhost(float dt)
    {
        if (ghost == null || !ghost.gameObject.activeSelf) return;
        _ghostT += dt;
        float rise = 4f;
        ghost.position = _ghostFrom + new Vector3(Mathf.Sin(_ghostT * 2.2f) * 0.25f, _ghostT * 0.9f, 0f);
        float k = _ghostT < 0.4f ? _ghostT / 0.4f : Mathf.Clamp01((rise - _ghostT) / 1f);
        ghost.localScale = new Vector3(k, k, k);
        if (_ghostT >= rise) ghost.gameObject.SetActive(false);
    }

    /// <summary>Speech bubble. The dead don't talk (the machines still try).</summary>
    public void Say(string text)
    {
        if (_dead) return;
        SayNow(text);
    }

    private void SayNow(string text)
    {
        if (bubble == null) return;
        bubble.text = text;
        if (bubbleRoot != null) bubbleRoot.SetActive(true);
        _bubbleT = 1.8f;
    }

    private void UpdateVisuals(VRCPlayerApi me, float dt)
    {
        // squash and stretch
        _squashT += dt;
        float s = _squashAmp * Mathf.Sin(_squashT * 26f) * Mathf.Exp(-_squashT * 5f);
        if (visual != null)
        {
            if (stretch > 0.02f && stretchDir.sqrMagnitude > 0.001f)
            {
                // spaghettified: long and thin, pointing at whatever is eating it
                visual.rotation = Quaternion.FromToRotation(Vector3.up, stretchDir.normalized);
                float thin = 1f / Mathf.Sqrt(1f + stretch);
                visual.localScale = new Vector3(thin, 1f + stretch, thin);
                _stretched = true;
            }
            else
            {
                if (_stretched) { visual.localRotation = Quaternion.identity; _stretched = false; }
                visual.localScale = new Vector3(1f + s, 1f - s, 1f + s);
            }
        }

        // mouth
        _ouchT -= dt;
        bool ouch = _ouchT > 0f || _dead;
        if (ouch != _ouchShown)
        {
            _ouchShown = ouch;
            if (mouthSmile != null) mouthSmile.SetActive(!ouch);
            if (mouthOuch != null) mouthOuch.SetActive(ouch);
        }

        // eyelids: half-lidded smug look, squeeze shut when hit, blink now and then
        _blinkT -= dt;
        float want = -22f;
        if (_ouchT > 0f) want = 55f;
        else if (_blinkT < 0.12f) want = 80f;
        if (_blinkT < 0f) _blinkT = Random.Range(2.5f, 5.5f);
        _lidAngle = Mathf.Lerp(_lidAngle, want, Mathf.Clamp01(dt * 25f));
        if (lidL != null) lidL.localRotation = Quaternion.Euler(_lidAngle, 0f, 0f);
        if (lidR != null) lidR.localRotation = Quaternion.Euler(_lidAngle, 0f, 0f);

        UpdateBlood(dt);
        UpdateScreams(dt);
        UpdateGhost(dt);

        Vector3 head = Utilities.IsValid(me) ? me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position : transform.position + Vector3.back * 3f;

        // HUD above the ball, always facing you
        if (hud != null)
        {
            hud.position = transform.position + Vector3.up * (radius + 0.55f);
            Vector3 away = hud.position - head;
            if (away.sqrMagnitude > 0.0001f) hud.rotation = Quaternion.LookRotation(away, Vector3.up);
            float far = Mathf.Clamp(away.magnitude / 8f, 1f, 4f);   // stays readable from the ground under the skyscraper
            hud.localScale = new Vector3(far, far, far);
            if (healthFill != null && manager != null)
            {
                float f = Mathf.Clamp01(manager.health / Mathf.Max(1f, manager.maxHealth));
                healthFill.localScale = new Vector3(Mathf.Max(0.0001f, f), 1f, 1f);
                healthFill.localPosition = new Vector3(-0.5f + f * 0.5f, 0f, 0f);
                if (_fillMat != null) _fillMat.color = Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.2f, 0.85f, 0.25f), f);
            }
        }

        if (_bubbleT > 0f)
        {
            _bubbleT -= dt;
            if (_bubbleT <= 0f && bubbleRoot != null) bubbleRoot.SetActive(false);
        }

        if (_popT > 0f && popRoot != null)
        {
            _popT -= dt;
            Transform pt = popRoot;
            pt.position += Vector3.up * dt * 0.6f;
            Vector3 away = pt.position - head;
            if (away.sqrMagnitude > 0.0001f) pt.rotation = Quaternion.LookRotation(away, Vector3.up);
            float k = (1f + Mathf.Max(0f, _popT - 0.7f) * 2.5f) * Mathf.Clamp(away.magnitude / 6f, 1f, 5f);
            pt.localScale = new Vector3(k, k, k);
            if (_popT <= 0f) popRoot.gameObject.SetActive(false);
        }
    }
}

using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The Other Side: where you end up, very rarely, if you fall far enough into the bottomless pit.
/// A dim red world where the tables are turned and the Fluffys are torturing humans. Everything
/// here is local scenery (nothing synced): mallets swinging, spits turning, people screaming, Fluffys
/// giggling. You wake up back in the Fluffy House after a while, or when you touch the way out.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffOtherSide : UdonSharpBehaviour
{
    public Transform arrival;           // where you land
    public Transform wakeSpot;          // where you wake up (the Fluffy House)
    public Transform center;
    public float areaRadius = 45f;
    public float stay = 75f;            // seconds before you wake up on your own
    public TextMeshPro timerText;

    [Header("Animation")]
    public Transform[] spinners;        // turn forever round spinAxes[i] (local), spinSpeeds[i] degrees a second
    public Vector3[] spinAxes;
    public float[] spinSpeeds;
    public Transform[] hitters;         // mallets: wind up slowly, slam down; local X rotation
    public float[] hitPeriods;
    public ParticleSystem[] hitBlood;   // burst on each slam (same index as hitters)
    public AudioSource[] hitAudio;
    public AudioClip[] hitClips;
    public Transform[] bobbers;         // bounce up and down (giggling Fluffys)
    public Transform[] shakers;         // tremble (the victims)

    [Header("Sound")]
    public AudioSource[] screamers;
    public AudioClip[] screams;
    public AudioSource[] gigglers;
    public AudioClip giggle;

    private Quaternion[] _hitBase;
    private float[] _hitLast;
    private Vector3[] _bobBase, _shakeBase;
    private float[] _nextScream, _nextGiggle;
    private float _arrived = -1f;
    private bool _near;

    void Start()
    {
        int n = hitters != null ? hitters.Length : 0;
        _hitBase = new Quaternion[n];
        _hitLast = new float[n];
        for (int i = 0; i < n; i++) if (hitters[i] != null) _hitBase[i] = hitters[i].localRotation;
        n = bobbers != null ? bobbers.Length : 0;
        _bobBase = new Vector3[n];
        for (int i = 0; i < n; i++) if (bobbers[i] != null) _bobBase[i] = bobbers[i].localPosition;
        n = shakers != null ? shakers.Length : 0;
        _shakeBase = new Vector3[n];
        for (int i = 0; i < n; i++) if (shakers[i] != null) _shakeBase[i] = shakers[i].localPosition;
        _nextScream = new float[screamers != null ? screamers.Length : 0];
        _nextGiggle = new float[gigglers != null ? gigglers.Length : 0];
        for (int i = 0; i < _nextScream.Length; i++) _nextScream[i] = Random.Range(0.5f, 4f);
        for (int i = 0; i < _nextGiggle.Length; i++) _nextGiggle[i] = Random.Range(1f, 6f);
        if (timerText != null) timerText.text = "";
    }

    /// <summary>Called by the pit for the local player.</summary>
    public void Arrive()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || arrival == null) return;
        me.TeleportTo(arrival.position, arrival.rotation);
        _arrived = Time.time;
        SendCustomEventDelayedSeconds(nameof(Settle), 0.1f);
    }

    public void Settle()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me)) me.SetVelocity(Vector3.zero);   // you were falling quite fast
    }

    /// <summary>The way out (also happens on its own after a while).</summary>
    public void WakeUp()
    {
        _arrived = -1f;
        if (timerText != null) timerText.text = "";
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && wakeSpot != null) me.TeleportTo(wakeSpot.position, wakeSpot.rotation);
    }

    void Update()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || center == null) return;
        _near = (me.GetPosition() - center.position).sqrMagnitude < areaRadius * areaRadius * 4f;
        if (!_near)                                  // nobody to perform for: don't bother animating
        {
            if (_arrived > 0f && Time.time - _arrived > 3f) _arrived = -1f;   // left some other way (the teleport has had time to land)
            return;
        }

        float now = Time.time;
        if (_arrived > 0f)
        {
            float left = stay - (now - _arrived);
            if (left <= 0f) { WakeUp(); return; }
            if (timerText != null) timerText.text = "You will wake up in " + Mathf.CeilToInt(left) + "...";
        }

        for (int i = 0; i < spinners.Length; i++)
            if (spinners[i] != null) spinners[i].Rotate(spinAxes[i], spinSpeeds[i] * Time.deltaTime, Space.Self);

        for (int i = 0; i < hitters.Length; i++)
        {
            if (hitters[i] == null) continue;
            float u = Mathf.Repeat(now / hitPeriods[i] + i * 0.37f, 1f);
            float angle;
            if (u < 0.72f) angle = -110f * Mathf.SmoothStep(0f, 1f, u / 0.72f);           // wind up
            else if (u < 0.8f) angle = -110f * (1f - (u - 0.72f) / 0.08f);               // SLAM
            else angle = 0f;                                                              // rest on the head
            hitters[i].localRotation = _hitBase[i] * Quaternion.Euler(angle, 0f, 0f);
            if (_hitLast[i] < 0.8f && u >= 0.8f)
            {
                if (hitBlood != null && i < hitBlood.Length && hitBlood[i] != null) hitBlood[i].Emit(40);
                if (hitAudio != null && i < hitAudio.Length && hitAudio[i] != null && hitClips != null && hitClips.Length > 0)
                {
                    hitAudio[i].pitch = Random.Range(0.85f, 1.1f);
                    hitAudio[i].PlayOneShot(hitClips[Random.Range(0, hitClips.Length)]);
                }
            }
            _hitLast[i] = u;
        }

        for (int i = 0; i < bobbers.Length; i++)
            if (bobbers[i] != null)
                bobbers[i].localPosition = _bobBase[i] + Vector3.up * Mathf.Abs(Mathf.Sin(now * 5f + i * 1.7f)) * 0.18f;

        for (int i = 0; i < shakers.Length; i++)
            if (shakers[i] != null)
                shakers[i].localPosition = _shakeBase[i] + Random.insideUnitSphere * 0.025f;

        for (int i = 0; i < _nextScream.Length; i++)
        {
            if (now < _nextScream[i] || screamers[i] == null || screams == null || screams.Length == 0) continue;
            _nextScream[i] = now + Random.Range(2.5f, 6f);
            screamers[i].pitch = Random.Range(0.9f, 1.08f);
            screamers[i].PlayOneShot(screams[Random.Range(0, screams.Length)]);
        }
        for (int i = 0; i < _nextGiggle.Length; i++)
        {
            if (now < _nextGiggle[i] || gigglers[i] == null || giggle == null) continue;
            _nextGiggle[i] = now + Random.Range(3f, 9f);
            gigglers[i].pitch = Random.Range(0.85f, 1.25f);
            gigglers[i].PlayOneShot(giggle);
        }
    }
}

using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// A black hole hanging in the air. Everything inside pullRadius gets dragged in, swirling round as
/// it goes: Fluffys, thrown weapons and balls, and you. Fluffys stretch out into noodles as they
/// get close, and at the event horizon they're spaghettified (dead). Whatever goes in comes out
/// again a few seconds later, flung up out of the bottomless pit.
///
/// Each Fluffy's and item's owner runs its pull (physics is the owner's job); everyone runs the
/// noodle stretch, and each player pulls themselves. The on/off switch and the count are synced.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffBlackHole : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public GameObject[] items;
    public Transform core;
    public Transform exit;              // the bottomless pit's rim: where swallowed things come back out
    public float pullRadius = 16f;
    public float horizon = 1.7f;
    public float strength = 55f;        // pull (m/s²) right at the horizon, fading to 0 at pullRadius
    public float playerStrength = 30f;
    public float swirl = 0.45f;         // sideways part of the pull, so things spiral in
    public float holdTime = 4f;         // how long it keeps what it ate
    public Transform disk;              // spun
    public float diskSpeed = 70f;
    public Transform debris;            // spun slowly the other way
    public AudioSource gulp;
    public AudioClip gulpClip;
    public TextMeshPro counter;
    public TextMeshPro switchLabel;
    public string[] backLines;

    [UdonSynced] public bool active = true;
    [UdonSynced] public int eaten;

    private int[] _state;               // 0 free, 1 inside
    private float[] _when;
    private bool _meInside;
    private int _heard;

    void Start()
    {
        int n = fluffies != null ? fluffies.Length : 0;
        _state = new int[n];
        _when = new float[n];
        Show();
    }

    // ---------------------------------------------------------------- the switch and the sign

    public void Toggle()
    {
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        active = !active;
        RequestSerialization();
        Show();
    }

    public override void OnDeserialization()
    {
        if (eaten > _heard) Gulp();     // someone else's thing just went in: everyone hears it
        _heard = eaten;
        Show();
    }

    private void Show()
    {
        if (switchLabel != null) switchLabel.text = active ? "Gravity: ON" : "Gravity: OFF";
        if (counter != null)
            counter.text = "<b>SWALLOWED: " + eaten + "</b>\n<size=55%>" +
                           (active ? "It all comes back out of the bottomless pit. Mostly in one piece." : "Sleeping. Probably.") + "</size>";
    }

    private void Count()
    {
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        eaten++;
        _heard = eaten;
        Gulp();
        RequestSerialization();
        Show();
    }

    /// <summary>Acceleration towards the hole for something at <paramref name="pos"/>, zero if out of reach.</summary>
    private Vector3 Pull(Vector3 pos, float power)
    {
        Vector3 d = core.position - pos;
        float dist = d.magnitude;
        if (dist > pullRadius || dist < 0.001f) return Vector3.zero;
        float k = 1f - Mathf.Max(0f, dist - horizon) / (pullRadius - horizon);
        Vector3 inward = d / dist;
        Vector3 side = Vector3.Cross(Vector3.up, inward);
        return (inward + side * swirl) * (power * k * k + 1.5f);
    }

    // ---------------------------------------------------------------- every frame

    void Update()
    {
        if (core == null) return;
        float dt = Time.deltaTime;
        if (disk != null) disk.Rotate(Vector3.up, diskSpeed * dt, Space.Self);
        if (debris != null) debris.Rotate(Vector3.up, -diskSpeed * 0.15f * dt, Space.Self);
        UpdateFluffies(dt);
        UpdateItems(dt);
        UpdateMe(dt);
    }

    private void UpdateFluffies(float dt)
    {
        if (fluffies == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null) continue;
            bool mine = Networking.IsOwner(f.gameObject);
            Vector3 pos = f.transform.position;
            Vector3 d = core.position - pos;
            float dist = d.magnitude;

            if (_state[i] == 1)
            {
                f.stretch = 0f;
                if (!mine) { _state[i] = 0; continue; }
                if (Time.time >= _when[i]) SpitOut(i, f);
                continue;
            }

            // everyone sees it stretch out as it nears the horizon
            float near = Mathf.Clamp01(1f - (dist - horizon) / 5f);
            f.stretch = active ? near * near * 3f : 0f;
            f.stretchDir = d;

            if (!active || !mine || f.IsHeld() || f.IsHeldByMachine() || dist > pullRadius) continue;
            if (dist <= horizon)
            {
                _state[i] = 1;
                _when[i] = Time.time + holdTime;
                f.stretch = 0f;
                if (f.manager != null && !f.manager.dead)
                    f.Damage(pos, d, 0f, Mathf.Max(1f, f.manager.health), FluffyTarget.KindVoid);
                f.HoldAt(core, 0f, Vector3.zero);
                Count();
                continue;
            }
            if (f.body != null && !f.body.isKinematic) f.body.velocity += Pull(pos, strength) * dt;
        }
    }

    private void SpitOut(int i, FluffyTarget f)
    {
        _state[i] = 0;
        if (exit == null) { f.Release(Vector3.zero); f.SnapHome(); return; }
        f.SummonTo(exit.position + Vector3.down * 1.5f);
        f.Release(Fling());
        if (backLines != null && backLines.Length > 0) f.Say(backLines[Random.Range(0, backLines.Length)]);
    }

    private Vector3 Fling()
    {
        float a = Random.Range(0f, Mathf.PI * 2f);
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(2.5f, 4f) + Vector3.up * Random.Range(14f, 17f);
    }

    private void UpdateItems(float dt)
    {
        if (!active || items == null) return;
        for (int i = 0; i < items.Length; i++)
        {
            GameObject go = items[i];
            if (!Utilities.IsValid(go) || !Networking.IsOwner(go)) continue;
            Vector3 pos = go.transform.position;
            if ((core.position - pos).sqrMagnitude > pullRadius * pullRadius) continue;
            VRC_Pickup p = (VRC_Pickup)go.GetComponent(typeof(VRC_Pickup));
            if (p != null && p.IsHeld) continue;
            Rigidbody rb = (Rigidbody)go.GetComponent(typeof(Rigidbody));
            if (rb == null) continue;
            if ((core.position - pos).sqrMagnitude <= horizon * horizon)
            {
                if (exit == null) continue;
                go.transform.position = exit.position + Vector3.down * 1.5f;
                rb.velocity = Fling();
                rb.angularVelocity = Random.insideUnitSphere * 6f;
                VRCObjectSync s = (VRCObjectSync)go.GetComponent(typeof(VRCObjectSync));
                if (s != null) s.FlagDiscontinuity();
                Count();
                continue;
            }
            if (rb.isKinematic) continue;
            rb.WakeUp();
            rb.velocity += Pull(pos, strength) * dt;
        }
    }

    private void UpdateMe(float dt)
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me) || !active) return;
        Vector3 pos = me.GetPosition() + Vector3.up * 0.9f;      // your middle, not your feet
        float dist = (core.position - pos).magnitude;
        if (dist > pullRadius) { _meInside = false; return; }
        if (dist <= horizon + 0.4f)
        {
            if (_meInside || exit == null) return;
            _meInside = true;
            Count();
            me.TeleportTo(exit.position + Vector3.down * 2f, me.GetRotation());
            SendCustomEventDelayedSeconds(nameof(LaunchMe), 0.1f);
            return;
        }
        _meInside = false;
        Vector3 v = me.GetVelocity() + Pull(pos, playerStrength) * dt;
        if (v.magnitude > 25f) v = v.normalized * 25f;
        me.SetVelocity(v);
    }

    public void LaunchMe()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me)) me.SetVelocity(Fling());
    }

    private void Gulp()
    {
        if (gulp != null && gulpClip != null) gulp.PlayOneShot(gulpClip);
    }
}

using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>
/// A slide tube, raft or lazy-river tube. The rider sits in this object's VRCStation and it
/// follows <see cref="path"/>. Positions come from the server clock, so every player sees
/// the same ride with nothing but a start time to sync.
///   Slides: press to ride. One rider at a time; the tube waits at the top again afterwards.
///   Loops (lazy river): the tube floats round forever; press to climb in, jump to get out.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class LodgeRide : UdonSharpBehaviour
{
    public Vector3[] path;          // world positions, about every half metre
    public float[] along;           // distance from the start to each point
    public float speed = 8f;        // metres per second
    public bool loop;
    public float loopOffset;        // metres; spreads lazy-river tubes round the loop
    public VRCStation station;

    [UdonSynced] double startTime = -100000;
    bool seated;
    float length;
    int hint;

    void Start()
    {
        length = along.Length > 0 ? along[along.Length - 1] : 0f;
        Place(0f);
    }

    public override void Interact()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (me == null || station == null) return;
        if (!loop)
        {
            if (Busy()) return;
            Networking.SetOwner(me, gameObject);
            startTime = Networking.GetServerTimeInSeconds() + 0.6;   // a moment to sit down
            RequestSerialization();
        }
        station.UseStation(me);
    }

    bool Busy()
    {
        double e = Networking.GetServerTimeInSeconds() - startTime;
        return e > -1.0 && e * speed < length + 2.0;
    }

    void Update()
    {
        if (length <= 0f) return;
        double now = Networking.GetServerTimeInSeconds();
        if (loop)
        {
            double x = now * speed + loopOffset;
            long laps = (long)(x / length);
            Place((float)(x - laps * (double)length));
            return;
        }
        double e = now - startTime;
        float d = (float)(e * speed);
        if (e < 0 || d > length + 2f)
        {
            Place(0f);
            if (seated && e >= 0) Leave();
            return;
        }
        Place(Mathf.Min(d, length));
        if (d >= length && seated) Leave();
    }

    void Leave()
    {
        seated = false;
        VRCPlayerApi me = Networking.LocalPlayer;
        if (me != null && station != null) station.ExitStation(me);
    }

    void Place(float d)
    {
        int n = path.Length;
        if (n < 2) return;
        // walk from the last segment: rides move forward, so this is usually one step
        if (hint >= n - 1 || along[hint] > d) hint = 0;
        while (hint < n - 2 && along[hint + 1] < d) hint++;
        float seg = along[hint + 1] - along[hint];
        float t = seg > 0.0001f ? (d - along[hint]) / seg : 0f;
        Vector3 a = path[hint], b = path[hint + 1];
        transform.position = Vector3.Lerp(a, b, Mathf.Clamp01(t));
        Vector3 dir = b - a;
        if (dir.sqrMagnitude > 0.0001f)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude < 0.0001f) flat = transform.forward;
            // lean with the slope, but never point straight down
            Vector3 look = flat.normalized + Vector3.up * Mathf.Clamp(dir.normalized.y, -0.8f, 0.8f);
            transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        }
    }

    public override void OnStationEntered(VRCPlayerApi player)
    {
        if (player != null && player.isLocal) seated = true;
    }

    public override void OnStationExited(VRCPlayerApi player)
    {
        if (player != null && player.isLocal) seated = false;
    }
}

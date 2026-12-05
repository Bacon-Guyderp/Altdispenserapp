using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The main elevator ("M L" on the plans): a real car that travels up and down its shaft between the
/// Entrance Zone and Light Containment. Anyone standing in it rides along. The landing doors only open
/// when the car is at that floor. Its position is worked out from the network clock, so everyone (and
/// late joiners) sees the car in the same place.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCPMainLift : UdonSharpBehaviour
{
    public SCPFacility facility;
    public Transform car;                  // moves on y only; its origin is the car's floor, centred
    public float yLow, yHigh;              // world y of the car floor at the bottom and top landings
    public SCPDoor doorLow, doorHigh;      // the landing doors
    public Vector3 halfSize = new Vector3(1.4f, 1.6f, 1.4f);
    public float speed = 2.2f;             // metres a second
    public float doorTime = 1.4f;          // doors close before it leaves
    public AudioSource hum, ding;
    public TextMeshPro[] displays;

    [UdonSynced] public int target = 1;    // 0 = bottom, 1 = top
    [UdonSynced] public int from = 1;
    [UdonSynced] public double departAt;   // network time it was called

    private int _arrivedShown = -1;
    private bool _wasMoving;
    private float _lastY;

    void Start()
    {
        _lastY = FloorY(target);
        PlaceCar(_lastY);
        ShowState();
    }

    float FloorY(int f) { return f == 0 ? yLow : yHigh; }

    double Now() { return Networking.GetServerTimeInSeconds(); }

    float TravelTime() { return Mathf.Abs(yHigh - yLow) / speed; }

    /// <summary>Where the car floor is right now.</summary>
    public float CarY()
    {
        if (from == target) return FloorY(target);
        float t = (float)(Now() - departAt) - doorTime;
        if (t <= 0f) return FloorY(from);
        float u = Mathf.Clamp01(t / TravelTime());
        u = u * u * (3f - 2f * u);
        return Mathf.Lerp(FloorY(from), FloorY(target), u);
    }

    public bool Moving()
    {
        if (from == target) return false;
        return (float)(Now() - departAt) < doorTime + TravelTime();
    }

    /// <summary>The car is standing at that floor (0 bottom, 1 top) with nothing to do.</summary>
    public bool IsAt(int f) { return !Moving() && target == f; }

    // buttons: the panel in the car sends it to the other floor; the landing buttons call it
    public void Toggle() { Go(1 - target); }
    public void CallLow() { Go(0); }
    public void CallHigh() { Go(1); }

    private void Go(int f)
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (Moving()) { if (p != null) p.Show("The elevator is already moving."); return; }
        if (target == f) { OpenAt(f); return; }
        if (facility != null && !facility.LiftWorking(0))
        {
            if (p != null) p.Show("<color=#ff5040>OUT OF SERVICE</color>: " + facility.LiftFault(0) + "\nTake the emergency stairs.");
            return;
        }
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        from = target;
        target = f;
        departAt = Now();
        RequestSerialization();
        CloseDoors();
        _arrivedShown = -1;
        ShowState();
    }

    private void OpenAt(int f)
    {
        SCPDoor d = f == 0 ? doorLow : doorHigh;
        if (d != null && !d.isOpen) d.SetOpen(true);
    }

    private void CloseDoors()
    {
        if (doorLow != null && doorLow.isOpen) doorLow.SetOpen(false);
        if (doorHigh != null && doorHigh.isOpen) doorHigh.SetOpen(false);
    }

    public override void OnDeserialization()
    {
        _arrivedShown = -1;
        ShowState();
    }

    void Update()
    {
        bool moving = Moving();
        float y = CarY();
        float vy = (y - _lastY) / Mathf.Max(Time.deltaTime, 0.0001f);
        PlaceCar(y);
        _lastY = y;

        // carry the local player along: match the car's vertical speed, never sink through its floor
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp != null && (moving || _wasMoving) && Inside(lp.GetPosition(), y))
        {
            Vector3 pos = lp.GetPosition();
            if (pos.y < y - 0.02f)
                lp.TeleportTo(new Vector3(pos.x, y + 0.02f, pos.z), lp.GetRotation(), VRC_SceneDescriptor.SpawnOrientation.AlignPlayerWithSpawnPoint, true);
            Vector3 v = lp.GetVelocity();
            lp.SetVelocity(new Vector3(v.x, moving ? vy : Mathf.Min(v.y, 0f), v.z));
        }

        if (_wasMoving && !moving)
        {
            if (ding != null) ding.Play();
            if (hum != null) hum.Stop();
        }
        if (!_wasMoving && moving && hum != null) hum.Play();
        _wasMoving = moving;

        if (!moving && _arrivedShown != target)
        {
            _arrivedShown = target;
            ShowState();
            if (Networking.IsOwner(gameObject) && from != target) OpenAt(target);
        }
    }

    private void PlaceCar(float y)
    {
        if (car == null) return;
        Vector3 p = car.position;
        p.y = y;
        car.position = p;
    }

    private bool Inside(Vector3 p, float carY)
    {
        if (car == null) return false;
        Vector3 l = car.InverseTransformPoint(new Vector3(p.x, carY, p.z));
        return Mathf.Abs(l.x) < halfSize.x && Mathf.Abs(l.z) < halfSize.z && p.y > carY - 1.2f && p.y < carY + halfSize.y * 2f;
    }

    public void ShowState()
    {
        if (displays == null) return;
        string s = Moving() ? (target == 1 ? "^  GOING UP" : "v  GOING DOWN")
                 : facility != null && !facility.LiftWorking(0) ? "<color=#ff4030>OUT OF SERVICE</color>"
                            : (target == 1 ? "ENTRANCE ZONE" : "LIGHT CONTAINMENT");
        for (int i = 0; i < displays.Length; i++)
            if (displays[i] != null) displays[i].text = s;
        if (Moving()) SendCustomEventDelayedSeconds(nameof(ShowState), 1f);
    }
}

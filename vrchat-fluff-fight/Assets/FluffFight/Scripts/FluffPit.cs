using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The bottomless pit. A square shaft through the ground that goes down into the dark. A Fluffy
/// that falls in wails all the way down (its scream fades with distance), dies when it gets
/// killDepth below the rim, and is sent back to its bed once it's returnDepth down (it respawns
/// there as usual). Run by each Fluffy's owner. Counts how many have been lost (synced).
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffPit : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform rim;               // centre of the hole at ground level (world axes)
    public float halfSize = 4f;         // the hole is 2 * halfSize across
    public float killDepth = 35f;
    public float returnDepth = 115f;
    public TextMeshPro counter;

    [UdonSynced] public int lost;

    private bool[] _gone;

    void Start()
    {
        _gone = new bool[fluffies != null ? fluffies.Length : 0];
        ShowCount();
    }

    void Update()
    {
        if (fluffies == null || rim == null) return;
        Vector3 r = rim.position;
        float edge = halfSize + 1f;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null) continue;
            Vector3 p = f.transform.position - r;
            bool inShaft = p.y < -2f && Mathf.Abs(p.x) < edge && Mathf.Abs(p.z) < edge;
            if (!inShaft) { _gone[i] = false; continue; }
            if (!Networking.IsOwner(f.gameObject)) continue;   // its owner runs it, everyone sees the result
            if (!_gone[i] && p.y < -killDepth)
            {
                _gone[i] = true;
                if (f.manager != null && !f.manager.dead)   // exactly what it has left, so it doesn't top the "biggest hit" board
                    f.Damage(f.transform.position, Vector3.down, 0f, Mathf.Max(1f, f.manager.health), FluffyTarget.KindPit);
                CountOne();
            }
            if (p.y < -returnDepth) f.SnapHome();    // lies dead on its bed until it respawns
        }
    }

    private void CountOne()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
        lost++;
        RequestSerialization();
        ShowCount();
    }

    public override void OnDeserialization() { ShowCount(); }

    private void ShowCount()
    {
        if (counter == null) return;
        counter.text = "<b>LOST TO THE PIT: " + lost + "</b>\n<size=55%>Toss a Fluffy over the fence. Walk the plank to jump in yourself.</size>";
    }
}

using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Spikes. A trigger box: when a Fluffy lands in it, it gets stuck on the spikes for a moment,
/// takes a big hit, then pops off. Reported by that Fluffy's owner. Each Fluffy has its own
/// stick point (same index), so several can be impaled at once.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffHazard : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform[] stickPoints;     // one per Fluffy, moved to where it lands; it's held there while stuck
    public float damage = 35f;
    public float stuckSeconds = 1.6f;
    public float popSpeed = 6f;

    private float[] _cool;

    void Start() { _cool = new float[fluffies != null ? fluffies.Length : 0]; }

    void Update()
    {
        for (int i = 0; i < _cool.Length; i++) _cool[i] -= Time.deltaTime;
    }

    void OnTriggerEnter(Collider other) { Check(other); }
    void OnTriggerStay(Collider other) { Check(other); }

    private void Check(Collider other)
    {
        if (other == null || fluffies == null) return;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget fluffy = fluffies[i];
            if (fluffy == null || other.gameObject != fluffy.gameObject) continue;
            if (_cool[i] > 0f || !Networking.IsOwner(fluffy.gameObject) || fluffy.IsHeld() || fluffy.IsHeldByMachine()) return;
            _cool[i] = stuckSeconds + 1f;
            Vector3 p = fluffy.transform.position;
            Transform stick = stickPoints[i];
            stick.position = p + Vector3.down * 0.15f;            // sink onto the points a little
            Vector3 pop = Vector3.up * popSpeed + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * 2.5f;
            fluffy.HoldAt(stick, stuckSeconds, pop);
            fluffy.Damage(p + Vector3.down * fluffy.radius, Vector3.down, 10f, damage, FluffyTarget.KindSpike);
            fluffy.Say(Random.value < 0.5f ? "OW OW OW OW!" : "POINTY!!");
            return;
        }
    }
}

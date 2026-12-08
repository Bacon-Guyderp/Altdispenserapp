using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Spikes. A trigger box: when Fluffy lands in it, it gets stuck on the spikes for a moment,
/// takes a big hit, then pops off. Reported by Fluffy's owner.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffHazard : UdonSharpBehaviour
{
    public FluffyTarget fluffy;
    public Transform stickPoint;        // moved to where Fluffy lands; it's held there while stuck
    public float damage = 35f;
    public float stuckSeconds = 1.6f;
    public float popSpeed = 6f;

    private float _cool;

    void Update() { _cool -= Time.deltaTime; }

    void OnTriggerEnter(Collider other) { Check(other); }
    void OnTriggerStay(Collider other) { Check(other); }

    private void Check(Collider other)
    {
        if (_cool > 0f || fluffy == null || other == null || other.gameObject != fluffy.gameObject) return;
        if (!Networking.IsOwner(fluffy.gameObject) || fluffy.IsHeld() || fluffy.IsHeldByMachine()) return;
        _cool = stuckSeconds + 1f;
        Vector3 p = fluffy.transform.position;
        stickPoint.position = p + Vector3.down * 0.15f;            // sink onto the points a little
        Vector3 pop = Vector3.up * popSpeed + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * 2.5f;
        fluffy.HoldAt(stickPoint, stuckSeconds, pop);
        fluffy.Damage(p + Vector3.down * fluffy.radius, Vector3.down, 10f, damage, FluffyTarget.KindSpike);
        fluffy.Say(Random.value < 0.5f ? "OW OW OW OW!" : "POINTY!!");
    }
}

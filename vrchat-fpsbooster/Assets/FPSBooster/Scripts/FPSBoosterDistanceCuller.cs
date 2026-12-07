using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Hides objects that are far from the local player. Only a few objects are checked each frame, so
/// the cost stays flat even with hundreds of targets. Each player culls on their own (nothing is synced).
///
/// Renderers-only mode (the default) just turns renderers off, so Udon scripts, colliders and audio
/// on the targets keep working. Turn it off to deactivate whole GameObjects, which also stops their
/// scripts, particles, lights and animators.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FPSBoosterDistanceCuller : UdonSharpBehaviour
{
    [Tooltip("Objects to hide when the player is far away. Children are included.")]
    public GameObject[] targets;

    [Tooltip("Distance in metres beyond which targets are hidden.")]
    public float cullDistance = 40f;

    [Tooltip("Optional per-target distance. Leave empty, or use 0 for an entry, to use Cull Distance.")]
    public float[] customDistances;

    [Tooltip("Extra metres a target must be past its distance before hiding, so it doesn't flicker at the edge.")]
    public float hysteresis = 3f;

    [Tooltip("How many targets to check per frame.")]
    public int checksPerFrame = 16;

    [Tooltip("Turn renderers off instead of deactivating whole GameObjects.")]
    public bool renderersOnly = true;

    [Tooltip("Re-read target positions every check. Only needed if targets move.")]
    public bool targetsMove = false;

    [Tooltip("Set by the FPS Booster Quality Menu. 1 = normal, 0.5 = cull at half the distance.")]
    [HideInInspector] public float distanceScale = 1f;

    VRCPlayerApi _local;
    Vector3[] _centers;
    bool[] _shown;
    int _cursor;

    // Renderers of every target, flattened: target i owns _rends[_rendStart[i] .. +_rendCount[i]].
    Renderer[] _rends;
    bool[] _rendWasOn;
    int[] _rendStart;
    int[] _rendCount;

    void Start()
    {
        _local = Networking.LocalPlayer;
        if (targets == null) targets = new GameObject[0];
        int n = targets.Length;
        _centers = new Vector3[n];
        _shown = new bool[n];
        _rendStart = new int[n];
        _rendCount = new int[n];

        int total = 0;
        for (int i = 0; i < n; i++)
        {
            _shown[i] = true;
            if (targets[i] == null) continue;
            _rendStart[i] = total;
            _rendCount[i] = renderersOnly ? targets[i].GetComponentsInChildren<Renderer>(true).Length : 0;
            total += _rendCount[i];
        }

        _rends = new Renderer[total];
        _rendWasOn = new bool[total];
        for (int i = 0; i < n; i++)
        {
            if (targets[i] == null) continue;
            _centers[i] = CenterOf(i);
            if (!renderersOnly) continue;
            Renderer[] rs = targets[i].GetComponentsInChildren<Renderer>(true);
            for (int k = 0; k < rs.Length; k++)
            {
                _rends[_rendStart[i] + k] = rs[k];
                _rendWasOn[_rendStart[i] + k] = rs[k].enabled;
            }
        }
    }

    Vector3 CenterOf(int i)
    {
        // Use the bounds of the target's renderers when it has any, so big objects cull from their middle.
        Renderer r = targets[i].GetComponentInChildren<Renderer>(true);
        return r != null ? r.bounds.center : targets[i].transform.position;
    }

    void Update()
    {
        if (_local == null || !Utilities.IsValid(_local)) { _local = Networking.LocalPlayer; return; }
        int n = targets.Length;
        if (n == 0) return;

        Vector3 head = _local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
        int checks = Mathf.Min(checksPerFrame, n);
        for (int c = 0; c < checks; c++)
        {
            int i = _cursor;
            _cursor = (_cursor + 1) % n;
            if (targets[i] == null) continue;
            if (targetsMove) _centers[i] = CenterOf(i);

            float d = cullDistance;
            if (customDistances != null && i < customDistances.Length && customDistances[i] > 0f) d = customDistances[i];
            d *= distanceScale;

            float sqr = (_centers[i] - head).sqrMagnitude;
            if (_shown[i])
            {
                float hide = d + hysteresis;
                if (sqr > hide * hide) SetShown(i, false);
            }
            else if (sqr < d * d)
            {
                SetShown(i, true);
            }
        }
    }

    void SetShown(int i, bool show)
    {
        _shown[i] = show;
        if (!renderersOnly) { targets[i].SetActive(show); return; }
        int end = _rendStart[i] + _rendCount[i];
        for (int k = _rendStart[i]; k < end; k++)
        {
            if (_rends[k] == null) continue;
            // Only bring back renderers that were on to begin with.
            _rends[k].enabled = show && _rendWasOn[k];
        }
    }

    /// <summary>Shows everything again, for example while the quality menu is on High.</summary>
    public void ShowAll()
    {
        for (int i = 0; i < targets.Length; i++) if (targets[i] != null) SetShown(i, true);
    }
}

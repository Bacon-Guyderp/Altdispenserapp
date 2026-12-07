using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Performance: hides the floors you're not on. The builder merges the level's static geometry into one group per
/// floor band (a zone's storey; the stair towers and lift shaft are groups of their own), and this switches each group
/// on only while the local player is within a few metres of its height and within reach of it sideways. Floors are
/// 14 m apart, so from one floor nothing on the others could be seen anyway; Unity just stops having to cull and draw
/// it. It also hides (Renderer.enabled) the renderers that couldn't be merged but never move off their floor: signs'
/// and labels' text, glass, imported models of the props and contained objects, doors. Colliders, scripts, SCPs that
/// walk, items and guns are never touched. Local only, no sync.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPCuller : UdonSharpBehaviour
{
    public GameObject[] groups;
    public float[] y0, y1, x0, z0, x1, z1;     // each group's extent (floor of its lowest room to the top of its tallest)
    public float margin = 4f;                  // how far above or below a group you still see it (stairs, lift doors)
    public float reach = 90f;                  // sideways: past the far clip plane there's nothing to draw
    public int perFrame = 6;                   // groups checked each frame
    public Renderer[] rends;                   // the loose renderers, grouped by floor band...
    public int[] rStart, rEnd;                 // ...group i owns rends[rStart[i] .. rEnd[i]-1]

    private int _i;
    private bool[] _on;

    void Update()
    {
        if (groups == null || groups.Length == 0) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null) return;
        Vector3 p = lp.GetPosition();
        int n = groups.Length;
        float r2 = reach * reach;
        for (int k = 0; k < perFrame && k < n; k++)
        {
            _i = (_i + 1) % n;
            GameObject g = groups[_i];
            if (g == null) continue;
            float dx = Mathf.Max(0f, Mathf.Max(x0[_i] - p.x, p.x - x1[_i]));
            float dz = Mathf.Max(0f, Mathf.Max(z0[_i] - p.z, p.z - z1[_i]));
            bool on = p.y > y0[_i] - margin && p.y < y1[_i] + margin && dx * dx + dz * dz < r2;
            if (g.activeSelf != on) g.SetActive(on);
            if (_on == null) { _on = new bool[n]; for (int q = 0; q < n; q++) _on[q] = true; }
            if (_on[_i] != on && rends != null && rStart != null && _i < rStart.Length)
            {
                for (int q = rStart[_i]; q < rEnd[_i]; q++)
                    if (rends[q] != null) rends[q].enabled = on;
            }
            _on[_i] = on;
        }
    }
}

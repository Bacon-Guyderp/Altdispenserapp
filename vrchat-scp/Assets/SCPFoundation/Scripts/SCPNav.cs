using UdonSharp;
using UnityEngine;

/// <summary>
/// The facility's floor plan and walking graph, filled in by the builder from Data/layout.json.
/// Breached SCPs path along it: one node in the middle of every room plus one in front of
/// each doorway, joined wherever a straight line stays inside a room.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPNav : UdonSharpBehaviour
{
    // rooms
    public float[] roomX0, roomZ0, roomX1, roomZ1, roomY0, roomY1;
    public string[] roomName, roomZone;
    // nodes
    public float[] nodeX, nodeZ, nodeY;   // nodeY: the floor each node stands on (the facility has several)
    public int[] nodeRoom;
    public int[] adjStart;   // neighbours of node i are adj[adjStart[i] .. adjStart[i+1]-1]
    public int[] adj;
    public int[] nodeLift;   // the lift (SCPFacility lift id) a node rides from, or -1: its edge to the other floor shuts when the lift is down
    public SCPFacility facility;

    private int[] _prev, _queue;

    void Start() { Init(); }

    private void Init()
    {
        if (_prev != null || nodeX == null) return;
        _prev = new int[nodeX.Length];
        _queue = new int[nodeX.Length];
    }

    public int NodeCount() { return nodeX == null ? 0 : nodeX.Length; }

    public Vector3 NodePos(int i) { return new Vector3(nodeX[i], nodeY != null && nodeY.Length > i ? nodeY[i] : 0f, nodeZ[i]); }

    /// <summary>Index of the room containing p, or -1. Where floors are stacked, the highest one p stands on.</summary>
    public int RoomAt(Vector3 p)
    {
        if (roomX0 == null) return -1;
        int best = -1;
        for (int i = 0; i < roomX0.Length; i++)
        {
            if (p.x < roomX0[i] || p.x > roomX1[i] || p.z < roomZ0[i] || p.z > roomZ1[i]) continue;
            if (roomY0 != null && (p.y < roomY0[i] - 0.6f || p.y > roomY1[i])) continue;
            if (best < 0 || (roomY0 != null && roomY0[i] > roomY0[best])) best = i;
        }
        return best;
    }

    public string RoomName(int room) { return room < 0 ? "" : roomName[room]; }
    public string RoomZone(int room) { return room < 0 ? "" : roomZone[room]; }

    /// <summary>The closest node that can be walked to in a straight line: one in the same room if possible.</summary>
    public int NearestNode(Vector3 p)
    {
        int room = RoomAt(p);
        int best = -1;
        float bestD = float.MaxValue;
        for (int pass = 0; pass < 2 && best < 0; pass++)
        {
            for (int i = 0; i < nodeX.Length; i++)
            {
                if (pass == 0 && room >= 0 && nodeRoom[i] != room) continue;
                float dx = nodeX[i] - p.x, dz = nodeZ[i] - p.z;
                float d = dx * dx + dz * dz;
                if (nodeY != null && nodeY.Length > i) { float dy = nodeY[i] - p.y; d += dy * dy * 25f; }   // stay on this floor
                if (d < bestD) { bestD = d; best = i; }
            }
        }
        return best;
    }

    /// <summary>A random node, preferably in the given zone ("" = anywhere).</summary>
    public int RandomNode(string zone)
    {
        int n = NodeCount();
        if (n == 0) return -1;
        for (int tries = 0; tries < 30; tries++)
        {
            int i = Random.Range(0, n);
            if (zone == "" || roomZone[nodeRoom[i]] == zone) return i;
        }
        return Random.Range(0, n);
    }

    /// <summary>The node is a lift stop and that lift is out of service.</summary>
    public bool LiftClosed(int node)
    {
        if (nodeLift == null || node < 0 || node >= nodeLift.Length || nodeLift[node] < 0 || facility == null) return false;
        return !facility.LiftWorking(nodeLift[node]);
    }

    /// <summary>Breadth-first search from one node to another. Fills outPath with the node indices
    /// to walk (excluding the start) and returns how many; 0 when unreachable or already there.</summary>
    public int FindPath(int from, int to, int[] outPath)
    {
        Init();
        if (from < 0 || to < 0 || from == to) return 0;
        int n = nodeX.Length;
        for (int i = 0; i < n; i++) _prev[i] = -2;
        int head = 0, tail = 0;
        _queue[tail++] = from;
        _prev[from] = -1;
        while (head < tail)
        {
            int cur = _queue[head++];
            if (cur == to) break;
            bool liftDown = LiftClosed(cur);
            for (int k = adjStart[cur]; k < adjStart[cur + 1]; k++)
            {
                int m = adj[k];
                if (_prev[m] != -2) continue;
                if (liftDown && nodeLift[m] == nodeLift[cur] && Mathf.Abs(nodeY[m] - nodeY[cur]) > 2f) continue;   // take the stairs
                _prev[m] = cur;
                _queue[tail++] = m;
            }
        }
        if (_prev[to] == -2) return 0;
        int len = 0;
        for (int c = to; c != from && c >= 0; c = _prev[c]) len++;
        if (len > outPath.Length) len = outPath.Length;
        int idx = len - 1;
        for (int c = to; c != from && c >= 0 && idx >= 0; c = _prev[c]) outPath[idx--] = c;
        return len;
    }
}

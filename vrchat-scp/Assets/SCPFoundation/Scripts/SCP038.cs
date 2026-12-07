using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// SCP-038, the Everything Tree (scp-wiki.wikidot.com/scp-038). An apple tree that copies whatever touches its bark.
///   Objects: anything pressed against the trunk (held or dropped) buds on a branch, swells, ripens and drops as a real,
///   working copy: a copy of a stun gun fires, a copy of SCP-005 opens doors. (The world holds one spare of every kind
///   of object in a stash under the floor; growing a copy brings that spare out. In the article copies mature within
///   minutes; here in growSeconds.)
///   People: lean on the bark and a pod swells at its foot. A copy of you grows out of it: a camera photographs your
///   actual avatar at that moment and the copy stands there wearing it, turning to look at whoever looks at it.
///   VRChat can't copy an avatar's 3D model, so it's a life-size cut-out of you. It ages very fast and ferments away.
/// Ownership: whoever starts a growth takes the tree; the owner delivers ripe copies.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCP038 : UdonSharpBehaviour
{
    public SCPFacility facility;
    public Transform trunk;                 // the foot of the trunk
    public float barkRadius = 0.75f, barkHeight = 2.4f;
    public float growSeconds = 30f, lifeSeconds = 150f;
    public SCPItem[] pool;                  // one spare of every kind of object, in the stash
    public string[] poolKey;                // SCPItem.cloneKey of each
    public float stashY = -1000f;
    public Transform[] spots;               // where copies bud on the branches
    public Transform[] buds;                // a green bud at each spot
    public Transform pod;                   // the pod a person's copy grows in
    public Transform cloneRoot;             // where a person's copy stands (turns to face the viewer)
    public Material snapMat;                // the copy: the photograph of their avatar (tinted as it ages)
    public GameObject fallbackFigure;       // a pale figure, for whoever joined too late to see the photograph taken
    public TextMeshPro cloneLabel;
    public Transform cloneLabelT, snapQuadT;  // the label's and the photograph's transforms (Udon can't reach them through the components)
    public Transform snapCam;               // the camera: switched on for a couple of frames to take the photograph
    public float snapHalfTan = 0.364f;      // tan(half the camera's field of view)
    public AudioSource sound;

    [UdonSynced] public int[] budItem = new int[6];
    [UdonSynced] public int[] budEnd = new int[6];
    [UdonSynced] public string cloneName = "";
    [UdonSynced] public int clonePlayer = -1;
    [UdonSynced] public int cloneEnd, cloneGone;

    private float _nextScan, _near, _nextSelf, _nextFar;
    private float[] _cool;
    private bool _inited, _snapped;
    private int _shownEnd, _snapFrames;
    private bool _shownAny;
    private float _quadH = 2f;

    void Start()
    {
        if (Networking.IsOwner(gameObject))
        {
            for (int i = 0; i < budItem.Length; i++) budItem[i] = -1;
            RequestSerialization();
        }
        if (snapCam != null) snapCam.gameObject.SetActive(false);
        _inited = true;
    }

    private int Now() { return Networking.GetServerTimeInMilliseconds(); }

    private bool AtBark(Vector3 q)
    {
        Vector3 b = trunk.position;
        float dx = q.x - b.x, dz = q.z - b.z;
        return dx * dx + dz * dz < barkRadius * barkRadius && q.y > b.y - 0.2f && q.y < b.y + barkHeight;
    }

    void Update()
    {
        if (trunk == null) return;
        // nobody near the tree on this client: once a second is plenty (buds still ripen, copies still expire)
        VRCPlayerApi lp0 = Networking.LocalPlayer;
        if (_snapFrames <= 0 && lp0 != null && (lp0.GetPosition() - trunk.position).sqrMagnitude > 1600f)
        {
            if (Time.time < _nextFar) return;
            _nextFar = Time.time + 1f;
        }
        int now = Now();
        SCPPlayer p = facility != null ? facility.player : null;

        // objects at the bark: each client handles the ones it owns (the one holding or last moving it)
        if (Time.time > _nextScan && facility != null && facility.items != null)
        {
            _nextScan = Time.time + 0.3f;
            if (_cool == null || _cool.Length != facility.items.Length) _cool = new float[facility.items.Length];
            for (int i = 0; i < facility.items.Length; i++)
            {
                SCPItem c = facility.items[i];
                if (c == null || Time.time < _cool[i]) continue;
                Vector3 q = c.transform.position;
                if (q.y < stashY || !AtBark(q) || !Networking.IsOwner(c.gameObject)) continue;
                _cool[i] = Time.time + 12f;
                Touch(c, p);
            }
        }

        // a person leaning on the bark
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp != null && p != null)
        {
            Vector3 b = trunk.position, me = lp.GetPosition();
            float dx = me.x - b.x, dz = me.z - b.z;
            bool close = dx * dx + dz * dz < (barkRadius + 0.2f) * (barkRadius + 0.2f) && Mathf.Abs(me.y - b.y) < 1f;
            _near = close ? _near + Time.deltaTime : 0f;
            if (_near > 2f && Time.time > _nextSelf)
            {
                _nextSelf = Time.time + 60f;
                _near = 0f;
                if (cloneName != "" && now - cloneGone < 0) p.Show("The bark is warm under your hand. The tree is busy with someone else.");
                else
                {
                    Own();
                    cloneName = lp.displayName;
                    clonePlayer = lp.playerId;
                    cloneEnd = now + Mathf.RoundToInt(growSeconds * 1000f);
                    cloneGone = cloneEnd + Mathf.RoundToInt(lifeSeconds * 1000f);
                    RequestSerialization();
                    p.ShowFor("<b>SCP-038</b>\nYour hand brushes the bark. It's warm... and at the foot of the tree, a pod begins to swell.\n<size=70%>You should have worn the hazmat suit.</size>", 7f);
                    if (sound != null) sound.Play();
                }
            }
        }

        // the owner: ripe buds drop their copies, a dead copy is cleared away
        if (_inited && Networking.IsOwner(gameObject))
        {
            bool dirty = false;
            for (int i = 0; i < budItem.Length && i < spots.Length; i++)
            {
                int k = budItem[i];
                if (k < 0 || now - budEnd[i] < 0) continue;
                if (pool != null && k < pool.Length && pool[k] != null)
                    pool[k].MoveTo(spots[i].position + Vector3.down * 0.15f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                budItem[i] = -1;
                dirty = true;
            }
            if (cloneName != "" && now - cloneGone > 0) { cloneName = ""; dirty = true; }
            if (dirty) RequestSerialization();
        }

        ShowBuds(now);
        ShowClone(now);
    }

    private void ShowBuds(int now)
    {
        for (int i = 0; i < buds.Length && i < budItem.Length; i++)
        {
            if (buds[i] == null) continue;
            bool on = budItem[i] >= 0;
            if (buds[i].gameObject.activeSelf != on) buds[i].gameObject.SetActive(on);
            if (on)
            {
                float f = Mathf.Clamp01(1f - (budEnd[i] - now) / (growSeconds * 1000f));
                buds[i].localScale = Vector3.one * (0.04f + 0.22f * f);
            }
        }
    }

    private void ShowClone(int now)
    {
        // a new copy: photograph them now, in the pose they're in
        if (cloneName != "" && (!_shownAny || cloneEnd != _shownEnd))
        {
            _shownAny = true;
            _shownEnd = cloneEnd;
            _snapped = false;
            // only while they're still at the tree (someone joining later sees the pale figure instead)
            if (now - cloneEnd < -(growSeconds - 5f) * 1000f) Snap();
        }
        if (_snapFrames > 0)
        {
            _snapFrames--;
            if (_snapFrames == 0) { if (snapCam != null) snapCam.gameObject.SetActive(false); _snapped = true; }
        }

        bool growing = cloneName != "" && now - cloneEnd < 0;
        bool standing = cloneName != "" && now - cloneEnd >= 0 && now - cloneGone < 0;
        if (pod != null)
        {
            if (pod.gameObject.activeSelf != growing) pod.gameObject.SetActive(growing);
            if (growing) pod.localScale = new Vector3(1f, 0.3f + 0.7f * Mathf.Clamp01(1f - (cloneEnd - now) / (growSeconds * 1000f)), 1f);
        }
        if (cloneRoot == null) return;
        if (cloneRoot.gameObject.activeSelf != standing) cloneRoot.gameObject.SetActive(standing);
        if (!standing) return;
        bool photo = _snapped && snapQuadT != null;
        if (snapQuadT != null && snapQuadT.gameObject.activeSelf != photo) snapQuadT.gameObject.SetActive(photo);
        if (fallbackFigure != null && fallbackFigure.activeSelf == photo) fallbackFigure.SetActive(!photo);

        float age = (now - cloneEnd) / (lifeSeconds * 1000f);
        if (photo)
        {
            // it ages: fresh, then greying, then brown and sagging as it ferments
            Color c = age < 0.35f ? Color.white : age < 0.7f ? Color.Lerp(Color.white, new Color(0.7f, 0.7f, 0.68f), (age - 0.35f) / 0.35f)
                                                              : Color.Lerp(new Color(0.7f, 0.7f, 0.68f), new Color(0.45f, 0.33f, 0.18f), (age - 0.7f) / 0.3f);
            if (snapMat != null) snapMat.SetColor("_Color", c);
            float sag = age < 0.7f ? 1f : Mathf.Lerp(1f, 0.82f, (age - 0.7f) / 0.3f);
            if (snapQuadT != null)
            {
                snapQuadT.localScale = new Vector3(_quadH * 0.5f, _quadH * sag, 1f);
                snapQuadT.localPosition = new Vector3(0f, _quadH * sag / 2f, 0f);
            }
        }
        // it turns to look at you
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp != null)
        {
            Vector3 d = lp.GetPosition() - cloneRoot.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) cloneRoot.rotation = Quaternion.LookRotation(-d);
        }
        if (cloneLabel != null)
        {
            string state = age < 0.35f ? "not breathing yet" : age < 0.7f ? "aging very fast" : "fermenting";
            cloneLabel.text = "<b>" + cloneName + "?</b>\n<size=70%>a copy grown on SCP-038: " + state + "</size>";
            if (cloneLabelT != null) cloneLabelT.localPosition = new Vector3(0f, (photo ? _quadH : 1.9f) + 0.25f, 0f);
        }
    }

    /// <summary>Point the camera at the person being copied and let it render for a frame or two.</summary>
    private void Snap()
    {
        if (snapCam == null) return;
        VRCPlayerApi who = VRCPlayerApi.GetPlayerById(clonePlayer);
        if (who == null || !who.IsValid()) return;
        Vector3 pos = who.GetPosition();
        Vector3 dir = pos - trunk.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir = dir.normalized;
        float eye = who.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position.y - pos.y;
        if (eye < 0.3f || eye > 6f) eye = 1.6f;
        _quadH = eye * 1.12f + 0.15f;
        float dist = (_quadH / 2f) / snapHalfTan + 0.2f;
        snapCam.SetPositionAndRotation(pos + dir * dist + Vector3.up * (_quadH / 2f), Quaternion.LookRotation(-dir));
        snapCam.gameObject.SetActive(true);
        _snapFrames = 3;
    }

    private void Own()
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
    }

    private void Touch(SCPItem c, SCPPlayer p)
    {
        int k = Free(c.cloneKey);
        if (k < 0)
        {
            if (p != null && c.IsHeld()) p.Show("You press it against the bark. The bark ripples... but the bud it starts withers. (Its spare is already out somewhere: someone's holding it.)");
            return;
        }
        int slot = -1;
        for (int i = 0; i < budItem.Length && i < spots.Length; i++) if (budItem[i] < 0) { slot = i; break; }
        if (slot < 0)
        {
            if (p != null && c.IsHeld()) p.Show("Every low branch already has a bud on it. Wait for one to ripen.");
            return;
        }
        Own();
        budItem[slot] = k;
        budEnd[slot] = Now() + Mathf.RoundToInt(growSeconds * 1000f);
        RequestSerialization();
        if (sound != null) sound.Play();
        string extra = c.itemType == "food" ? "\n<size=70%>A memo nailed to the trunk: <i>NO VENDING MACHINE ITEMS. - Dr. Klein</i>. Too late.</size>"
                                            : "\n<size=70%>It ripens and drops in about " + Mathf.RoundToInt(growSeconds) + " seconds.</size>";
        if (p != null) p.ShowFor("<b>SCP-038</b>\nThe bark ripples where it touches. A green bud swells on a branch above..." + extra, 6f);
    }

    /// <summary>The spare for this kind of object: one still in the stash, else one lying about (not held, not
    /// budding already). The object itself never counts as its own spare.</summary>
    private int Free(string key)
    {
        if (key == "" || pool == null || poolKey == null) return -1;
        int loose = -1;
        for (int i = 0; i < pool.Length && i < poolKey.Length; i++)
        {
            if (pool[i] == null || poolKey[i] != key || pool[i].IsHeld() || Budding(i) || AtBark(pool[i].transform.position)) continue;
            if (pool[i].transform.position.y < stashY) return i;
            if (loose < 0) loose = i;
        }
        return loose;
    }

    private bool Budding(int k)
    {
        for (int i = 0; i < budItem.Length; i++) if (budItem[i] == k) return true;
        return false;
    }
}

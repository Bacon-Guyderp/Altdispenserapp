using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Build the tallest tower you can from the blocks (local physics pickups: each player has their own). The board shows
/// the height of the highest resting block above the floor. RESET (FirHuntButton action 82) puts them back.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirStack : UdonSharpBehaviour
{
    public Transform[] blocks;
    public Rigidbody[] bodies;
    public VRC_Pickup[] pickups;
    public float blockHalf = 0.1f;
    public float zoneRadius = 0.75f;   // only blocks on the build spot count
    public float target;               // > 0: a line to build up to
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip recordClip, resetClip;

    public int argAction;
    public int argValue;

    Vector3[] home;
    Quaternion[] homeRot;
    float floorY, next, height, best;
    int reached;
    bool over;
    bool inited;

    void Start() { Init(); Show(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        home = new Vector3[blocks.Length]; homeRot = new Quaternion[blocks.Length];
        for (int i = 0; i < blocks.Length; i++) { home[i] = blocks[i].position; homeRot[i] = blocks[i].rotation; }
        floorY = transform.position.y;
    }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + 0.3f;
        Init();
        float h = 0f;
        for (int i = 0; i < blocks.Length; i++)
        {
            if (pickups != null && i < pickups.Length && pickups[i] != null && pickups[i].IsHeld) continue;
            if (bodies != null && i < bodies.Length && bodies[i] != null && bodies[i].velocity.magnitude > 0.05f) continue;
            Vector3 d = blocks[i].position - transform.position;
            if (new Vector2(d.x, d.z).magnitude > zoneRadius) continue;
            float top = blocks[i].position.y + blockHalf - floorY;
            if (top > h) h = top;
        }
        if (Mathf.Abs(h - height) > 0.01f)
        {
            height = h;
            if (target > 0f && height >= target && !over) { over = true; reached++; if (sfx != null && recordClip != null) sfx.PlayOneShot(recordClip, 0.9f); }
            if (height < target * 0.5f) over = false;
            if (height > best + 0.05f) { best = height; if (sfx != null && recordClip != null && best > blockHalf * 3f) sfx.PlayOneShot(recordClip, 0.7f); }
            Show();
        }
    }

    public void EvButton()
    {
        if (argAction != 82) return;
        Init();
        for (int i = 0; i < blocks.Length; i++)
        {
            blocks[i].position = home[i]; blocks[i].rotation = homeRot[i];
            if (bodies != null && i < bodies.Length && bodies[i] != null) bodies[i].velocity = Vector3.zero;
        }
        if (sfx != null && resetClip != null) sfx.PlayOneShot(resetClip, 0.7f);
        height = 0f; over = false; Show();
    }

    void Show()
    {
        if (board == null) return;
        if (target > 0f) board.text = "<b>" + title + "</b>\n<color=#ffd040>" + height.ToString("0.00") + " of " + target.ToString("0.0") + " m</color>" + (height >= target ? "  <color=#70ff90>MADE IT!</color>" : "") + "\n<size=70%>made it " + reached + " times</size>";
        else board.text = "<b>" + title + "</b>\ntallest: <color=#ffd040>" + height.ToString("0.00") + " m</color>\n<size=70%>best: " + best.ToString("0.00") + " m</size>";
    }

    public float Height() { return height; }
    public int Reached() { return reached; }
}

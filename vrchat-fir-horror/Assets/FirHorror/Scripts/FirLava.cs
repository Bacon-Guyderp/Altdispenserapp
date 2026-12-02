using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The floor is lava: step in it (a trigger over the lava) and you're back at the start. The bell at the end
/// (FirHuntButton action 76) rings, and counts your finishes. Some courses have stones that slide about (movers), and
/// some are against the clock: press GO at the start (action 83) and ring the bell within timeLimit seconds.
/// Each player's own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirLava : UdonSharpBehaviour
{
    public Transform start;
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip sizzleClip, finishClip;
    public string title = "";
    public Transform[] movers;         // stones that slide to and fro
    public Vector3 moveAmp = new Vector3(0.4f, 0, 0);
    public float moveSpeed = 1f;
    public float timeLimit;            // > 0: a race against the clock

    public int argAction;
    public int argValue;

    int finishes, falls, wins;
    float goAt = -1f, bestTime;
    Vector3[] home;
    bool inited;

    void Start() { Init(); Show(""); }

    void Init()
    {
        if (inited) return;
        inited = true;
        if (movers == null) movers = new Transform[0];
        home = new Vector3[movers.Length];
        for (int i = 0; i < movers.Length; i++) if (movers[i] != null) home[i] = movers[i].localPosition;
    }

    void Update()
    {
        Init();
        for (int i = 0; i < movers.Length; i++) if (movers[i] != null) movers[i].localPosition = home[i] + moveAmp * Mathf.Sin(Time.time * moveSpeed + i * 2.1f);
        if (goAt >= 0f && timeLimit > 0f && Time.frameCount % 15 == 0) Show("");
    }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal || start == null) return;
        falls++; goAt = -1f;
        if (sfx != null && sizzleClip != null) sfx.PlayOneShot(sizzleClip, 0.8f);
        player.TeleportTo(start.position, start.rotation);
        Show(timeLimit > 0f ? "back to the start! press GO" : "");
    }

    public void EvButton()
    {
        if (argAction == 83) { goAt = Time.time; Show("GO GO GO!"); return; }
        if (argAction != 76) return;
        finishes++;
        if (sfx != null && finishClip != null) sfx.PlayOneShot(finishClip, 0.8f);
        if (timeLimit > 0f)
        {
            if (goAt < 0f) { Show("press GO at the start first!"); return; }
            float t = Time.time - goAt; goAt = -1f;
            if (t <= timeLimit) { wins++; if (bestTime == 0f || t < bestTime) bestTime = t; Show("made it in " + t.ToString("0.0") + " s!"); }
            else Show("too slow! " + t.ToString("0.0") + " s");
            return;
        }
        Show("");
    }

    void Show(string msg)
    {
        if (board == null) return;
        if (timeLimit > 0f)
        {
            string clock = goAt >= 0f ? "time: " + (Time.time - goAt).ToString("0.0") + " of " + timeLimit.ToString("0") + " s" : (msg == "" ? "<size=80%>press GO, cross, ring the bell in " + timeLimit.ToString("0") + " s</size>" : msg);
            board.text = "<b>" + title + "</b>\n" + clock + "\n<size=70%>beaten: " + wins + "   best: " + (bestTime == 0f ? "-" : bestTime.ToString("0.0") + " s") + "   baths: " + falls + "</size>";
            return;
        }
        board.text = "<b>" + title + "</b>\n<size=80%>" + (msg == "" ? "cross without touching it. ring the bell at the end!" : msg) + "</size>\nfinished: <color=#ffd040>" + finishes + "</color>   baths: " + falls;
    }

    public int Finishes() { return finishes; }
    public int Falls() { return falls; }
    public int Wins() { return wins; }
}

using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>
/// A ball game in Rattlebone Manor. The balls (and pins) are pickups/physics objects with object sync, so everyone
/// sees the same game, and every client keeps the score from what it sees.
///   mode 0, bowling: counts the pins knocked over (tipped, or moved off their spot)
///   mode 1, a goal (a basket, a goal mouth, a golf hole): scores each time a ball enters the goal's box
/// The reset button (FirHuntButton, action 90) stands the pins up and sends the balls home.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirBallGame : UdonSharpBehaviour
{
    public int mode;
    public string title = "";
    public Transform[] balls;
    public VRCObjectSync[] ballSync;
    public Transform[] pins;
    public VRCObjectSync[] pinSync;
    public Rigidbody[] ballBodies;    // local games (no object sync): sent home by hand
    public Rigidbody[] pinBodies;
    public Transform goal;            // mode 1: the goal's box is +-goalSize/2 around it, in its own space
    public Vector3 goalSize = new Vector3(0.5f, 0.3f, 0.5f);
    public Transform[] goals;         // mode 1, several targets (else just `goal`), each worth goalPoints
    public int[] goalPoints;
    public Transform[] movers;        // things that slide to and fro (a moving target, a goalkeeper)
    public Vector3 moveAmp = new Vector3(0.4f, 0, 0);
    public float moveSpeed = 0.8f;
    public bool respawnOnScore;       // golf: the ball goes back to the tee after it drops
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip scoreClip, resetClip;

    public int argAction;
    public int argValue;

    Vector3[] pinHome, ballHome, moverHome;
    Quaternion[] pinRot, ballRot;
    int score, best, lastDown;
    float next, cool, respawnAt;
    bool inited;

    void Start() { Init(); Show(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        pinHome = new Vector3[pins.Length]; pinRot = new Quaternion[pins.Length];
        for (int i = 0; i < pins.Length; i++) if (pins[i] != null) { pinHome[i] = pins[i].position; pinRot[i] = pins[i].rotation; }
        if (movers == null) movers = new Transform[0];
        moverHome = new Vector3[movers.Length];
        for (int i = 0; i < movers.Length; i++) if (movers[i] != null) moverHome[i] = movers[i].localPosition;
        if (goals == null || goals.Length == 0) { goals = new Transform[1]; goals[0] = goal; }
        if (goalPoints == null || goalPoints.Length != goals.Length) { goalPoints = new int[goals.Length]; for (int i = 0; i < goals.Length; i++) goalPoints[i] = 1; }
        ballHome = new Vector3[balls.Length]; ballRot = new Quaternion[balls.Length];
        for (int i = 0; i < balls.Length; i++) if (balls[i] != null) { ballHome[i] = balls[i].position; ballRot[i] = balls[i].rotation; }
    }

    void Update()
    {
        if (moverHome != null) for (int i = 0; i < movers.Length; i++) if (movers[i] != null) movers[i].localPosition = moverHome[i] + moveAmp * Mathf.Sin(Time.time * moveSpeed + i * 1.9f);
        if (Time.time < next) return;
        next = Time.time + 0.2f;
        Init();
        if (mode == 0)
        {
            int down = PinsDown();
            if (down != lastDown)
            {
                if (down > lastDown) { Play(scoreClip); if (down > best) best = down; }
                lastDown = down; Show();
            }
        }
        else
        {
            if (respawnAt > 0f && Time.time > respawnAt) { respawnAt = 0f; SendBallsHome(); }
            if (Time.time < cool) return;
            for (int b = 0; b < balls.Length; b++)
            {
                if (balls[b] == null) continue;
                int hit = -1;
                for (int k = 0; k < goals.Length && hit < 0; k++)
                {
                    if (goals[k] == null) continue;
                    Vector3 p = goals[k].InverseTransformPoint(balls[b].position);
                    if (Mathf.Abs(p.x) < goalSize.x * 0.5f && Mathf.Abs(p.y) < goalSize.y * 0.5f && Mathf.Abs(p.z) < goalSize.z * 0.5f) hit = k;
                }
                if (hit >= 0)
                {
                    score += goalPoints[hit]; if (score > best) best = score;
                    cool = Time.time + 1.5f;
                    Play(scoreClip); Show();
                    if (respawnOnScore) respawnAt = Time.time + 1.2f;
                    break;
                }
            }
        }
    }

    public int PinsDown()
    {
        Init();
        int down = 0;
        for (int i = 0; i < pins.Length; i++)
        {
            if (pins[i] == null) continue;
            if (Vector3.Dot(pins[i].rotation * Vector3.up, Vector3.up) < 0.8f || Vector3.Distance(pins[i].position, pinHome[i]) > 0.3f) down++;
        }
        return down;
    }

    public void EvButton()
    {
        if (argAction != 90) return;
        Init();
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int i = 0; i < pins.Length; i++)
        {
            if (pinSync != null && i < pinSync.Length && pinSync[i] != null) { if (Utilities.IsValid(lp)) Networking.SetOwner(lp, pinSync[i].gameObject); pinSync[i].Respawn(); }
            else if (pins[i] != null)
            {
                pins[i].position = pinHome[i]; pins[i].rotation = pinRot[i];
                if (pinBodies != null && i < pinBodies.Length && pinBodies[i] != null) { pinBodies[i].velocity = Vector3.zero; pinBodies[i].angularVelocity = Vector3.zero; }
            }
        }
        SendBallsHome();
        lastDown = 0; score = 0;
        Play(resetClip); Show();
    }

    void SendBallsHome()
    {
        Init();
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int b = 0; b < balls.Length; b++)
            if (ballSync != null && b < ballSync.Length && ballSync[b] != null)
            {
                if (Utilities.IsValid(lp)) Networking.SetOwner(lp, ballSync[b].gameObject);
                ballSync[b].Respawn();
            }
            else if (balls[b] != null)
            {
                balls[b].position = ballHome[b]; balls[b].rotation = ballRot[b];
                if (ballBodies != null && b < ballBodies.Length && ballBodies[b] != null) { ballBodies[b].velocity = Vector3.zero; ballBodies[b].angularVelocity = Vector3.zero; }
            }
    }

    void Show()
    {
        if (board == null) return;
        if (mode == 0) board.text = "<b>" + title + "</b>\npins down: <color=#ffd040>" + lastDown + " of " + pins.Length + "</color>" + (lastDown == pins.Length ? "  <color=#70ff90>STRIKE!</color>" : "") + "\n<size=70%>best: " + best + "</size>";
        else board.text = "<b>" + title + "</b>\n<color=#ffd040>" + score + "</color>\n<size=70%>best: " + best + "</size>";
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.9f); }

    public int Score() { return mode == 0 ? lastDown : score; }
}

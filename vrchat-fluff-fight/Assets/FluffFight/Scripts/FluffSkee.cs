using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// SKEE-FLUFF: giant skee-ball, with Fluffys for balls. Roll (or throw) a Fluffy up the lane, over
/// the hump and onto the tilted target. Where it comes to rest decides the score: the rings are
/// worth 10 to 50 and the two little corner cups 100. Then it drops down the hole (bonk) and rolls
/// back out of the return chute. Press START for a game of nine balls; the high score is kept.
///
/// Each Fluffy's owner scores it; the score, balls left and high score are synced here.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class FluffSkee : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform target;            // the board: local X across, Y up the slope, -Z out of the face
    public Vector2 boardHalf = new Vector2(3.5f, 3.8f);
    public Vector2 ringCenter = new Vector2(0f, 0.9f);
    public float[] ringRadii;           // inner to outer
    public int[] ringPoints;            // for each ring; anywhere else on the board scores outerPoints
    public int outerPoints = 10;
    public Vector2[] cups;              // the corner cups
    public float cupRadius = 0.7f;
    public int cupPoints = 100;
    public Transform hole;              // where a scored Fluffy waits, out of sight behind the board
    public Transform returnPoint;       // forward = the way it rolls back out
    public float settleSpeed = 1.2f;
    public int ballsPerGame = 9;
    public TextMeshPro display;
    public TextMeshPro flash;           // big "+50!" over the board
    public AudioSource sound;
    public AudioClip scoreClip, bullseyeClip, startClip, overClip;
    public ParticleSystem confetti;

    [UdonSynced] public int score, ballsLeft, highScore;
    [UdonSynced] public bool playing;
    [UdonSynced] public string highName = "";
    [UdonSynced] public int lastPoints, scoreSeq;

    private float[] _still;             // how long each Fluffy has sat still on the board
    private float[] _back;              // when each captured Fluffy comes back out (0 = not captured)
    private int _seenSeq;
    private float _flashT;

    void Start()
    {
        int n = fluffies != null ? fluffies.Length : 0;
        _still = new float[n];
        _back = new float[n];
        _seenSeq = scoreSeq;
        Show();
    }

    public void StartGame()
    {
        Take();
        score = 0;
        ballsLeft = ballsPerGame;
        playing = true;
        RequestSerialization();
        Play(startClip);
        Show();
    }

    private void Take()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (Utilities.IsValid(me) && !Networking.IsOwner(gameObject)) Networking.SetOwner(me, gameObject);
    }

    public override void OnDeserialization()
    {
        if (scoreSeq != _seenSeq) { _seenSeq = scoreSeq; Celebrate(lastPoints); }
        Show();
    }

    private int PointsAt(Vector3 local)
    {
        if (cups != null)
            for (int i = 0; i < cups.Length; i++)
                if ((new Vector2(local.x, local.y) - cups[i]).magnitude < cupRadius) return cupPoints;
        float d = (new Vector2(local.x, local.y) - ringCenter).magnitude;
        for (int i = 0; i < ringRadii.Length; i++)
            if (d < ringRadii[i]) return ringPoints[i];
        return outerPoints;
    }

    void Update()
    {
        _flashT -= Time.deltaTime;
        if (flash != null && _flashT <= 0f && flash.text != "") flash.text = "";
    }

    void FixedUpdate()
    {
        if (fluffies == null || target == null) return;
        float dt = Time.fixedDeltaTime;
        for (int i = 0; i < fluffies.Length; i++)
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject)) { _still[i] = 0f; _back[i] = 0f; continue; }

            if (_back[i] > 0f)                       // down the hole: roll it back out on time
            {
                if (!f.IsHeldByMachine()) { _back[i] = 0f; continue; }
                if (Time.time >= _back[i])
                {
                    _back[i] = 0f;
                    f.SummonTo(returnPoint.position);
                    f.Release(returnPoint.forward * 2.5f);
                }
                continue;
            }
            if (f.IsHeld() || f.IsHeldByMachine() || f.body == null) { _still[i] = 0f; continue; }

            Vector3 p = target.InverseTransformPoint(f.transform.position);
            bool onBoard = Mathf.Abs(p.x) < boardHalf.x && p.y < boardHalf.y && p.y > -boardHalf.y - 0.9f && p.z > -1.3f && p.z < 0.3f;   // (the gutter at the foot counts)
            if (!onBoard || f.body.velocity.magnitude > settleSpeed) { _still[i] = 0f; continue; }
            _still[i] += dt;
            if (_still[i] < 0.4f) continue;

            _still[i] = 0f;
            int pts = PointsAt(p);
            f.HoldAt(hole, 0f, Vector3.zero);
            _back[i] = Time.time + 1.5f;
            f.Damage(f.transform.position, target.forward, 6f, 3f + pts / 5f, FluffyTarget.KindBonk);
            f.Say(pts >= cupPoints ? "Why is it always the corner?!" : "+" + pts + "... ow.");
            Scored(pts);
        }
    }

    private void Scored(int pts)
    {
        Take();
        if (playing)
        {
            score += pts;
            ballsLeft--;
            if (ballsLeft <= 0)
            {
                playing = false;
                Play(overClip);
                if (score > highScore)
                {
                    highScore = score;
                    VRCPlayerApi me = Networking.LocalPlayer;
                    highName = Utilities.IsValid(me) ? me.displayName : "";
                }
            }
        }
        lastPoints = pts;
        scoreSeq++;
        _seenSeq = scoreSeq;
        RequestSerialization();
        Celebrate(pts);
        Show();
    }

    private void Celebrate(int pts)
    {
        bool big = pts >= cupPoints;
        Play(big ? bullseyeClip : scoreClip);
        if (big && confetti != null) confetti.Emit(150);
        if (flash != null)
        {
            flash.text = big ? "<color=#ff60d0>+" + pts + "!!!</color>" : "+" + pts + "!";
            _flashT = 1.6f;
        }
    }

    private void Play(AudioClip c) { if (sound != null && c != null) sound.PlayOneShot(c); }

    private void Show()
    {
        if (display == null) return;
        string line = playing ? "SCORE <color=#ffd040>" + score + "</color>    BALLS <color=#ffd040>" + ballsLeft + "</color>"
                              : (ballsLeft <= 0 && score > 0 ? "GAME OVER - <color=#ffd040>" + score + "</color>" : "PRESS START  -  9 FLUFFYS A GAME");
        display.text = "<b>" + line + "</b>\n<size=60%>HIGH SCORE " + highScore + (highName != "" ? "  (" + highName + ")" : "") + "</size>";
    }
}

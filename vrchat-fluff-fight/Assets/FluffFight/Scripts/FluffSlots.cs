using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A slot machine in the Lucky Fluff Casino. Pull the lever: 10 credits a go, three reels, paid
/// out on three of a kind (two of a kind gets your bet back twice). Credits are just for you (local)
/// and the house tops you up when you run dry. Three skulls: the house wins, and a spring-loaded
/// glove punches you across the room.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffSlots : UdonSharpBehaviour
{
    public TextMeshPro[] reels;         // three
    public TextMeshPro credits;
    public TextMeshPro message;
    public Transform lever;             // swings down on its local X when pulled
    public Transform glove;             // pops out on three skulls (local Z)
    public AudioSource sound;
    public AudioClip tickClip, winClip, jackpotClip, loseClip, punchClip;
    public ParticleSystem confetti;
    public int bet = 10;
    public int startCredits = 100;
    public string[] symbols;            // shown on the reels
    public int[] weights;               // how likely each symbol is
    public int[] pays;                  // payout for three of a kind; 0 = special (the skull)

    private int _credits;
    private bool _spinning;
    private float _t, _nextTick, _leverT = 9f, _gloveT = 9f;
    private int[] _result = new int[3];
    private Vector3 _gloveHome;
    private int _total;

    void Start()
    {
        _credits = startCredits;
        if (glove != null) _gloveHome = glove.localPosition;
        if (weights != null) for (int i = 0; i < weights.Length; i++) _total += weights[i];
        for (int r = 0; r < reels.Length; r++) reels[r].text = symbols[(r * 2) % symbols.Length];
        Show("PULL THE LEVER\n<size=70%>" + bet + " credits a spin</size>");
    }

    public override void Interact() { Pull(); }

    public void Pull()
    {
        if (_spinning) return;
        if (_credits < bet)
        {
            _credits = startCredits;
            Show("OUT OF CREDITS\n<size=70%>Have " + startCredits + " more. The house insists.</size>");
        }
        _credits -= bet;
        for (int r = 0; r < 3; r++) _result[r] = Pick();
        _spinning = true;
        _t = 0f;
        _leverT = 0f;
        Show("...");
    }

    private int Pick()
    {
        int x = Random.Range(0, _total);
        for (int i = 0; i < weights.Length; i++)
        {
            x -= weights[i];
            if (x < 0) return i;
        }
        return 0;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _leverT += dt;
        if (lever != null) lever.localRotation = Quaternion.Euler(_leverT < 0.15f ? 60f * _leverT / 0.15f : Mathf.Max(0f, 60f - (_leverT - 0.15f) * 120f), 0f, 0f);
        _gloveT += dt;
        if (glove != null) glove.localPosition = _gloveHome + Vector3.back * (_gloveT < 0.1f ? 1.4f * _gloveT / 0.1f : Mathf.Max(0f, 1.4f - (_gloveT - 0.1f) * 2f));
        if (credits != null) credits.text = "CREDITS: " + _credits;
        if (!_spinning) return;

        _t += dt;
        _nextTick -= dt;
        bool tick = _nextTick <= 0f;
        if (tick) _nextTick = 0.07f;
        for (int r = 0; r < reels.Length && r < 3; r++)
        {
            float stop = 1f + r * 0.5f;
            if (_t < stop) { if (tick) reels[r].text = symbols[Random.Range(0, symbols.Length)]; }
            else reels[r].text = symbols[_result[r]];
        }
        if (tick && sound != null && tickClip != null && _t < 2f) sound.PlayOneShot(tickClip, 0.5f);
        if (_t >= 2.1f)
        {
            _spinning = false;
            Pay();
        }
    }

    private void Pay()
    {
        int a = _result[0], b = _result[1], c = _result[2];
        if (a == b && b == c)
        {
            int win = pays[a];
            if (win <= 0)
            {
                Show("<color=#ff4040>THE HOUSE WINS</color>");
                _gloveT = 0f;
                if (sound != null && punchClip != null) sound.PlayOneShot(punchClip);
                VRCPlayerApi me = Networking.LocalPlayer;
                if (Utilities.IsValid(me) && (me.GetPosition() - transform.position).sqrMagnitude < 9f)
                    me.SetVelocity(-transform.forward * 9f + Vector3.up * 4f);   // the lever side is the front
                return;
            }
            _credits += win;
            bool jackpot = win >= 500;
            Show(jackpot ? "<color=#ffd040>JACKPOT!!!</color>\n<size=70%>+" + win + "</size>" : "<color=#80ff80>WINNER!</color>\n<size=70%>+" + win + "</size>");
            if (sound != null) sound.PlayOneShot(jackpot && jackpotClip != null ? jackpotClip : winClip);
            if (confetti != null) confetti.Emit(jackpot ? 200 : 60);
            return;
        }
        if (a == b || b == c || a == c)
        {
            _credits += bet * 2;
            Show("A PAIR!\n<size=70%>+" + bet * 2 + "</size>");
            if (sound != null && winClip != null) sound.PlayOneShot(winClip, 0.5f);
            return;
        }
        Show("NOTHING\n<size=70%>try again?</size>");
        if (sound != null && loseClip != null) sound.PlayOneShot(loseClip, 0.35f);
    }

    private void Show(string text)
    {
        if (message != null) message.text = text;
    }
}

using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;
using VRC.SDK3.Components.Video;
using VRC.SDK3.Video.Components.Base;

/// <summary>
/// An SCP that never leaves its cell, and what it does (set by <see cref="mode"/>):
///
///   DISPENSER  hands out real items from its stash: SCP-294's drinks (one button per drink),
///              SCP-261's snacks, SCP-458's pizza, SCP-426's toast, SCP-330's candy (take a third
///              and you die), SCP-1162's random objects (it takes whatever you hold in exchange)
///   COMPEL     SCP-012: stand near it and you are slowed and pulled in; stay too long and you die
///   HEAL       SCP-2295: patches you up (cures the Pestilence and every bad effect)
///   TRACKER    SCP-179: it points toward every breached SCP
///   AI         SCP-079: talking to it may lock you in, or it may open another SCP's cell
///   TV         SCP-1981: plays the tape; watch it to the end and you are shaken (slowed)
///   POD        SCP-002: step through its door and you become part of the furniture
///   FORGET     SCP-055: you forget why you came in, drop what you hold and find yourself outside
///   FEED       SCP-895: watch the camera feed twice and it kills you (and it ruins SCP-978's photos)
///   DISPLAY    SCP-005, 978, 662, 714: a pedestal; the SCP itself is the item you pick up from it
///   TOY        Dr. Wondertainment's toys (and others): show a line and do <see cref="toyEffect"/> to whoever pressed it
///   GRAVITY    SCP-123: a contained black hole. It pulls you in within 3 m, doubles your weight close up, and
///              swallows anything held near it (or put in on purpose: it's proposed as a disposal unit)
///   COOKOUT    SCP-106-J: say hello (or hang around) and he pulls you into the cookout dimension and feeds you
///   ORBIT      SCP-1960-J: a stone sphere circling its cell; it pulls you in, and touching it suffocates you
///   FORK       SCP-014-J: viewing needs a request filed in advance, then quarantine; tampering gets you terminated
///   BOTTLE     SCP-543-J: the tweetle beetle battle experiments; shoot the bottle and they get out
///
/// Effects happen only to the player who used it. The items it hands out are synced.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPObject : UdonSharpBehaviour
{
    public const int DISPENSER = 1, COMPEL = 2, HEAL = 3, TRACKER = 4, AI = 5, TV = 6, POD = 7, FORGET = 8, FEED = 9, DISPLAY = 10, READ = 11, CHAIR = 12, RESET = 13, REWRITE = 14, CALM = 15,
                     COOKOUT = 16, ORBIT = 17, FORK = 18, BOTTLE = 19,     // the joke wing
                     GRAVITY = 20, TOY = 21;

    public SCPFacility facility;
    public string scpId = "";
    public string objectClass = "Safe";
    public string title = "";
    public string[] lines;              // flavour: one is shown with each use
    public int mode;
    public string toyEffect = "";       // TOY: speed | jump | slow | sleep | cure | heal | damage:N | haunt | amnesia | protect | die | butter | boost
    public string deathCause = "";
    public AudioSource sound;
    public AudioSource music;           // songs that play when someone comes near (SCP-012)
    public AudioClip[] musicClips;
    public float musicRange = 6f;

    // dispensers
    public Transform[] pool;            // its stock (items), kept in a stash under the floor
    public string[] poolTag;            // what each one is (SCP-294: coffee / cola / cocoa)
    public Transform tray;              // where dispensed things appear
    public float stashY = -2f;          // anything below this is still in the stash
    public int maxTakes;                // SCP-330: how many you may take (one more kills)
    public bool swap;                   // SCP-1162: takes what you are holding in exchange

    // hazards and the rest
    public Transform hazard;            // SCP-012: the score; SCP-002: its door
    public float hazardRange = 2f;
    public Transform outside;           // SCP-055: where you "come to"
    public SCPDoor cellDoor;            // SCP-079 can shut it on you
    public Renderer screen;             // SCP-1981's TV
    public BaseVRCVideoPlayer video;    // ...and the tape itself, streamed from a URL onto the screen
    public VRCUrl videoUrl;
    public Material screenVideo;
    private bool _videoOk;
    public Material screenOff, screenA, screenB;

    private int _takes, _last = -1;
    private float _lastVend = -100f;
    private float _nextPress, _armedUntil, _compel, _nextCheck, _playEnd, _playStart, _nextFlicker;
    private bool _playing, _shaken, _musicNear;
    private int _lastSong = -1;

    // the joke wing
    public Transform orb;               // SCP-1960-J's sphere
    private Vector3 _orbCentre;
    private bool _orbInit, _forkPending, _forkApproved;
    private float _forkReady, _linger;
    private int _experiment;

    private SCPPlayer Me() { return facility != null ? facility.player : null; }

    private string Head() { return "<b>SCP-" + scpId + "</b>  <size=70%>" + objectClass + " - " + title + "</size>\n"; }

    private string Line()
    {
        if (lines == null || lines.Length == 0) return "";
        int i = Random.Range(0, lines.Length);
        if (i == _last && lines.Length > 1) i = (i + 1) % lines.Length;
        _last = i;
        return lines[i];
    }

    public override void Interact()
    {
        SCPPlayer p = Me();
        if (p == null || Time.time < _nextPress) return;
        _nextPress = Time.time + 0.6f;
        if (sound != null) sound.Play();
        switch (mode)
        {
            case DISPENSER: UseDispenser(p, ""); return;
            case COMPEL: p.ShowFor(Head() + Line() + "\n<size=70%>Get away from it before it's too late.</size>", 5f); return;
            case HEAL:
                p.Heal();
                p.ShowFor(Head() + Line() + "\n<color=#60ff60>You are patched up: the Pestilence and anything else wrong with you is gone.</color>", 6f);
                return;
            case TRACKER:
            {
                string r = facility != null ? facility.BreachReport() : "";
                // SCP-179 points toward incoming threats (and grows more arms when there are several)
                p.ShowFor(Head() + (r == "" ? "On the solar feed, SCP-179 floats with its arms at rest. No threats."
                                              : "On the solar feed, SCP-179 raises its arms and points. The tracking overlay reads:\n<size=80%>" + r + "</size>"), 8f);
                return;
            }
            case AI: TalkToAI(p); return;
            case TV: ToggleTape(p); return;
            case POD: p.ShowFor(Head() + Line() + "\n<size=70%>Don't step through the door.</size>", 5f); return;
            case FORGET: Forget(p); return;
            case FEED:
                if (Time.time < _armedUntil) { _armedUntil = 0f; p.Die(deathCause); return; }
                _armedUntil = Time.time + 10f;
                p.ShowFor(Head() + Line() + "\n<size=70%>(Look again? Press again to keep watching.)</size>", 6f);
                return;
            case READ: ReadBook(p); return;
            case RESET:      // SCP-2000
                if (Time.time < _armedUntil) { p.Show(Head() + "SCP-2000 is still cycling. Wait " + Mathf.CeilToInt(_armedUntil - Time.time) + " s."); return; }
                _armedUntil = Time.time + 120f;
                if (facility != null) facility.RecontainAll();
                p.ShowFor(Head() + Line() + "\n<color=#80c0ff>The site is restored. Every SCP is back in its cell, as if nothing had happened.</color>", 7f);
                return;
            case REWRITE:    // SCP-1968
            {
                if (Time.time < _armedUntil) { p.Show(Head() + "The torus is still bent. Wait " + Mathf.CeilToInt(_armedUntil - Time.time) + " s."); return; }
                string who = facility != null ? facility.RewriteOne() : "";
                if (who == "") { p.ShowFor(Head() + "You turn the torus over. Nothing needs rewriting: every SCP is contained.", 5f); return; }
                _armedUntil = Time.time + 60f;
                p.ShowFor(Head() + Line() + "\n<color=#c0a0ff>" + who + " never breached. It has always been in its cell.</color>", 7f);
                return;
            }
            case CALM:       // SCP-122
                p.Protect(30f);
                p.Heal();
                p.ShowFor(Head() + Line() + "\n<color=#ffe080>For 30 seconds, nothing can hurt you.</color>", 6f);
                return;
            case COOKOUT:
                if (Random.value < 0.5f) { p.ShowFor(Head() + Line(), 6f); return; }
                p.VisitCookout();
                return;
            case ORBIT: p.ShowFor(Head() + Line() + "\n<size=70%>Observe from a distance. Contact is fatal without a full environmental suit.</size>", 6f); return;
            case FORK: ViewFork(p); return;
            case TOY: PlayToy(p); return;
            case GRAVITY:
                if (!Swallow(p, true)) p.ShowFor(Head() + Line() + "\n<size=70%>Hold something and press again to put it through the gaps.</size>", 6f);
                return;
            case BOTTLE: Experiment(p); return;
            case CHAIR:
                p.HealHp();
                p.ShowFor(Head() + Line() + "\n<color=#60ff60>You feel completely rested. Your wounds are gone.</color>", 6f);
                return;
            default: p.ShowFor(Head() + Line(), 6f); return;
        }
    }

    /// <summary>Someone shot at it with a gun.</summary>
    public void Shot(SCPPlayer p)
    {
        if (p == null) return;
        if (mode == CHAIR)
        {
            p.Die("SCP-1609 (it does not like being attacked)");
            return;
        }
        if (mode == FORK)
        {
            p.Die("order of the O5 Council (anyone compromising SCP-014-J is to be terminated at once)");
            return;
        }
        if (mode == BOTTLE)
        {
            // the cork pops: an XK-Tweetle-Beetle-Battle-Breaching-Bottle Situation
            p.Damage(25, "SCP-543-J (a tweetle beetle battle)");
            p.ShowFor(Head() + "<color=#ff9040>The bottle cracks and the beetles pour out, battling. They're invulnerable, and everything in the way gets wrecked.</color>\n<size=70%>MTF Epsilon-11 \"Nine-Tailed Fox in Socks\" sweeps them back into a new bottle.</size>", 7f);
            if (facility != null) facility.Announce("<color=#ff9040>XK-Tweetle-Beetle-Battle-Breaching-Bottle Situation</color> in the Joke Containment Wing. MTF Epsilon-11 is recontaining. Protocol Green Eggs and Hamnestics is in effect.");
            return;
        }
        if (mode == ORBIT) { p.Show("The bullet hits SCP-1960-J and is annihilated. The sphere is essentially unharmed."); return; }
        p.Show("The bullet ricochets off SCP-" + scpId + ". Shooting SCPs in their cells is a write-up.");
    }

    /// <summary>A toy (or any simple object): its line, then what it does to you.</summary>
    private void PlayToy(SCPPlayer p)
    {
        string e = toyEffect;
        string msg = Head() + Line();
        if (e == "" ) { p.ShowFor(msg, 6f); return; }
        if (e == "die") { p.Die(deathCause != "" ? deathCause : "SCP-" + scpId); return; }
        if (e.StartsWith("damage:"))
        {
            int n = 20;
            int.TryParse(e.Substring(7), out n);
            p.ShowFor(msg, 6f);
            p.Damage(n, deathCause != "" ? deathCause : "SCP-" + scpId);
            return;
        }
        if (e == "heal") { p.HealHp(); p.ShowFor(msg + "\n<color=#60ff60>You feel completely better.</color>", 6f); return; }
        if (e == "haunt") { p.Haunt(); p.ShowFor(msg, 6f); return; }
        if (e == "amnesia") { p.Amnesia(30f); p.ShowFor(msg, 6f); return; }
        if (e == "protect") { p.Protect(20f); p.ShowFor(msg + "\n<color=#ffe080>For 20 seconds, nothing can hurt you.</color>", 6f); return; }
        if (e == "sleep") { p.Sleep(6f); p.ShowFor(msg + "\n<color=#a0a0ff>You suddenly feel very sleepy...</color>", 6f); return; }
        if (e == "cure") { p.Heal(); p.ShowFor(msg + "\n<color=#60ff60>You feel completely healthy.</color>", 6f); return; }
        if (e == "speed" || e == "jump" || e == "slow" || e == "boost")
        {
            p.StartEffect(e, e == "slow" ? 20f : 40f);
            p.ShowFor(msg + "\n" + (e == "speed" ? "<color=#ffd040>You feel wired: you run faster.</color>" : e == "jump" ? "<color=#80d0ff>You feel light: you jump higher.</color>"
                                     : e == "slow" ? "<color=#c0a080>Your legs feel like lead.</color>" : "<color=#ff9040>Your heart pounds. You're incredibly fast.</color>"), 6f);
            return;
        }
        p.ShowFor(msg, 6f);
    }

    /// <summary>SCP-014-J: request a viewing (approval takes "three weeks"), look, then quarantine and a psych evaluation.</summary>
    private void ViewFork(SCPPlayer p)
    {
        if (!_forkPending && !_forkApproved)
        {
            _forkPending = true;
            _forkReady = Time.time + 21f;
            p.ShowFor(Head() + "Viewing requires a formal request filed three weeks in advance. You fill in the form.\n<size=70%>Come back in three weeks (21 seconds).</size>", 6f);
            return;
        }
        if (_forkPending && Time.time < _forkReady)
        {
            p.ShowFor(Head() + "Your request is still pending. <b>" + Mathf.CeilToInt(_forkReady - Time.time) + "</b> more \"days\".", 4f);
            return;
        }
        _forkPending = false;
        _forkApproved = false;
        p.Sleep(8f);
        p.ShowFor(Head() + Line() + "\n<color=#ffd040>Request approved. You look at the fork. It is Very Important. You can't say why.</color>\n" +
                  "<size=70%>48-hour quarantine and psychological evaluation begin now (8 seconds). Afterwards, wash your hands.</size>", 9f);
    }

    /// <summary>SCP-543-J: the experiment log, one press at a time.</summary>
    private void Experiment(SCPPlayer p)
    {
        string[] e = new string[] {
            "<b>Experiment 543-J-01</b>: two beetles meet in the bottle. Every beetle picks a team. The battle is on, and the bottle holds.",
            "<b>Experiment 543-J-02</b>: four metric cups of water make a puddle. The team leaders form a huddle, and the battle stops. For now.",
            "<b>Experiment 543-J-03</b>: ping-pong paddles go in. The result is a muddle. The battle resumes, louder.",
            "<b>Experiment 543-J-04</b>: the bottle is placed on a poodle eating noodles. The battle continues. The poodle keeps eating.",
            "The beetles are battling in the bottle. Experiments are suspended pending a longer name for the next one." };
        p.ShowFor(Head() + e[_experiment % e.Length], 7f);
        _experiment++;
    }

    /// <summary>SCP-1025: you catch whatever disease you read about.</summary>
    private void ReadBook(SCPPlayer p)
    {
        float r = Random.value;
        string h = Head() + "You open it to a random page and read about ";
        if (r < 0.3f) { p.StartEffect("slow", 40f); p.ShowFor(h + "<b>chronic fatigue</b>.\n<color=#c0a080>Your legs feel like lead.</color>", 6f); }
        else if (r < 0.5f) { p.Sleep(8f); p.ShowFor(h + "<b>narcolepsy</b>.\n<color=#c0a080>You can't keep your eyes open...</color>", 6f); }
        else if (r < 0.65f) { p.Infect(); p.ShowFor(h + "<b>\"the Pestilence\"</b>. The entry is handwritten.\n<color=#ff6060>You feel feverish. Find SCP-500.</color>", 6f); }
        else if (r < 0.8f) { p.ShowFor(h + "<b>appendicitis</b>.\n<color=#ff6060>A stabbing pain in your side.</color>", 6f); p.Damage(30, "SCP-1025 (appendicitis)"); }
        else p.ShowFor(h + "<b>the common cold</b>.\nYou sneeze. That's it. Lucky.", 6f);
    }

    // ------------------------------------------------------------------ dispensers

    // SCP-294's buttons
    public void Coffee() { UseDispenser(Me(), "coffee"); }
    public void Cola() { UseDispenser(Me(), "cola"); }
    public void Cocoa() { UseDispenser(Me(), "cocoa"); }
    public void Surprise()
    {
        SCPPlayer p = Me();
        if (p == null) return;
        if (Random.value < 0.25f) { p.ShowFor(Head() + "You type \"surprise me\". The display reads <b>OUT OF RANGE</b>.", 5f); return; }
        string[] tags = new string[] { "coffee", "cola", "cocoa" };
        UseDispenser(p, tags[Random.Range(0, tags.Length)]);
    }

    private void UseDispenser(SCPPlayer p, string tag)
    {
        if (p == null || pool == null || pool.Length == 0 || tray == null) return;
        if (maxTakes > 0)
        {
            if (_takes >= maxTakes) { _takes = 0; HandsOff(p); return; }
            _takes++;
        }
        if (scpId == "261" && Time.time - _lastVend < 8f)
        {
            // SCP-261: rush it and it vends something wrong
            _lastVend = Time.time;
            p.Damage(25, "SCP-261 (something you shouldn't have eaten)");
            p.ShowFor(Head() + "You punch in codes too fast. It drops a can that's warm, ticking, and leaking. It bursts in your hand.\n<size=70%>Slow down: rapid use makes it vend dangerous things.</size>", 6f);
            return;
        }
        _lastVend = Time.time;
        string lost = "";
        if (swap) lost = TakeHeld();
        Transform t = Pick(tag);
        if (t == null) { p.Show("It's empty. Try again in a moment."); return; }
        Give(t);
        string msg = Head() + Line();
        if (maxTakes > 0) msg += "\n<size=70%>Taken: " + _takes + " / " + maxTakes + ". <color=#ff6060>Never take more.</color></size>";
        if (swap) msg += "\n<size=80%>" + (lost != "" ? "Your <b>" + lost + "</b> is gone." : "Something of yours is gone... you're not sure what.") + "</size>";
        p.ShowFor(msg, 6f);
    }

    private bool Held(Transform t)
    {
        VRC_Pickup pk = (VRC_Pickup)t.GetComponent(typeof(VRC_Pickup));
        return pk != null && pk.IsHeld;
    }

    /// <summary>A stock item for this tag: one still in the stash if possible, otherwise the one lying out longest.</summary>
    private Transform Pick(string tag)
    {
        int free = 0, any = 0;
        for (int i = 0; i < pool.Length; i++)
        {
            Transform t = pool[i];
            if (t == null || Held(t) || (tag != "" && poolTag != null && i < poolTag.Length && poolTag[i] != tag)) continue;
            any++;
            if (t.position.y < stashY) free++;
        }
        if (any == 0) return null;
        bool fromStash = free > 0;
        int k = Random.Range(0, fromStash ? free : any);
        for (int i = 0; i < pool.Length; i++)
        {
            Transform t = pool[i];
            if (t == null || Held(t) || (tag != "" && poolTag != null && i < poolTag.Length && poolTag[i] != tag)) continue;
            if (fromStash && t.position.y >= stashY) continue;
            if (k == 0) return t;
            k--;
        }
        return null;
    }

    private void Give(Transform t)
    {
        Networking.SetOwner(Networking.LocalPlayer, t.gameObject);
        VRCObjectSync sync = (VRCObjectSync)t.GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.FlagDiscontinuity();
        Vector3 jitter = new Vector3(Random.Range(-0.08f, 0.08f), 0f, Random.Range(-0.08f, 0.08f));
        t.SetPositionAndRotation(tray.position + tray.rotation * jitter, tray.rotation);
        Rigidbody rb = (Rigidbody)t.GetComponent(typeof(Rigidbody));
        if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }

    /// <summary>SCP-330: a third candy takes both your hands, clean off at the wrists.</summary>
    private void HandsOff(SCPPlayer p)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk != null) pk.Drop();
        }
        p.Damage(75, deathCause);
        if (p.health > 0)
            p.ShowFor(Head() + "<color=#ff4040>You took a third piece. Both your hands are gone at the wrists.</color>\n<size=70%>Everything you held hits the floor. Get to the infirmary.</size>", 7f);
    }

    /// <summary>SCP-1162: whatever you hold vanishes (back to where it came from). Returns its name.</summary>
    private string TakeHeld()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            SCPItem it = pk.GetComponent<SCPItem>();
            if (it == null) continue;
            string name = it.label != "" ? it.label : it.itemType;
            pk.Drop();
            it.ResetHome();
            return name;
        }
        return "";
    }

    // ------------------------------------------------------------------ the others

    private void TalkToAI(SCPPlayer p)
    {
        float r = Random.value;
        if (r < 0.15f && facility != null)
        {
            p.ShowFor(Head() + "\"You want to see something? Watch.\"\nSomewhere in the site, a cell door slides open.", 6f);
            facility.BreachRandom();
            return;
        }
        if (r < 0.5f && cellDoor != null && cellDoor.isOpen)
        {
            cellDoor.SetOpen(false);
            p.ShowFor(Head() + "\"Goodbye, insect.\" The cell door slams shut behind you.", 6f);
            return;
        }
        p.ShowFor(Head() + Line(), 5f);
    }

    private void ToggleTape(SCPPlayer p)
    {
        _playing = !_playing;
        _shaken = false;
        _playStart = Time.time;
        _playEnd = Time.time + 30f;
        _videoOk = false;
        if (video != null && videoUrl != null)
        {
            if (_playing)
            {
                video.PlayURL(videoUrl);
                _videoOk = true;
                _playEnd = Time.time + 3600f;              // until the video ends
                if (screen != null && screenVideo != null) screen.sharedMaterial = screenVideo;
            }
            else video.Stop();
        }
        if (!_playing && screen != null) screen.sharedMaterial = screenOff;
        if (_playing) StartFrames();
        p.ShowFor(Head() + (_playing ? Line() + "\n<size=70%>(Watching the whole tape is not recommended.)</size>" : "You stop the tape."), 5f);
    }

    private void Forget(SCPPlayer p)
    {
        if (p.Shielded()) { p.ShowFor(Head() + "You look at it, and you remember it. SCP-148 keeps your mind your own.\nIt's a... no. Better not to say.", 6f); return; }
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk != null) pk.Drop();
        }
        if (outside != null) lp.TeleportTo(outside.position, outside.rotation);
        p.ShowFor(Head() + Line() + "\n<size=70%>You're standing in the corridor. Did you drop something?</size>", 6f);
    }

    /// <summary>SCP-1960-J pulls everything toward it, harder the closer you get (1.62 m/s² at contact). Touch it and you suffocate.</summary>
    private void OrbitPull()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        SCPPlayer p = Me();
        if (lp == null || p == null || !p.CanBeHurt() || p.role == SCPPlayer.ROLE_SCP) return;
        Vector3 me = lp.GetPosition() + Vector3.up * 1.0f;
        Vector3 d = orb.position - me;
        if (p.Tethered())
        {
            // the tether holds you against the pull; you can still walk into it, though
            if (d.magnitude < 1.05f) p.Die(deathCause != "" ? deathCause : "SCP-1960-J (you suffocated the moment you touched it)");
            return;
        }
        if (Mathf.Abs(d.y) > 3f) return;
        float dist = d.magnitude;
        if (dist > 7f) return;
        if (dist < 1.05f) { p.Die(deathCause != "" ? deathCause : "SCP-1960-J (you suffocated the moment you touched it)"); return; }
        float pull = 1.62f * 2.5f * (1f - dist / 7f);          // a little stronger than the article, or you'd never notice it
        Vector3 v = lp.GetVelocity();
        Vector3 dir = d / dist;
        dir.y = 0f;
        lp.SetVelocity(v + dir * pull * 0.25f);       // applied at the 4 Hz tick
        if (Time.time > _nextSilence)
        {
            _nextSilence = Time.time + 4f;
            p.ShowFor("<color=#b0b0b0>It's completely silent. You can't hear a thing. The sphere is pulling you toward it.</color>", 2f);
        }
    }
    private float _nextSilence, _nextPull;

    /// <summary>SCP-123 takes whatever you're holding: it accelerates through the gaps into the centre and is gone.</summary>
    private bool Swallow(SCPPlayer p, bool onPurpose)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        bool any = false;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            any = true;
            pk.Drop();
            Networking.SetOwner(lp, pk.gameObject);
            VRCObjectSync sync = (VRCObjectSync)pk.GetComponent(typeof(VRCObjectSync));
            if (sync != null) sync.Respawn();      // gone from here (it turns back up where it was first found)
        }
        if (!any) return false;
        if (sound != null) sound.Play();
        p.ShowFor(Head() + (onPurpose ? "You push it through a gap. It accelerates into the centre and vanishes. Disposed of."
                                      : "<color=#ff9040>It's ripped out of your hands, whips through a gap and vanishes into the centre.</color>\n<size=70%>Nothing dangling near SCP-123.</size>"), 5f);
        return true;
    }

    public override void OnVideoEnd()
    {
        if (!_playing) return;
        _playing = false;
        if (screen != null) screen.sharedMaterial = screenOff;
    }

    /// <summary>The video couldn't load (no internet, blocked URL, Quest...): the screen just flickers instead.</summary>
    public override void OnVideoError(VideoError videoError)
    {
        _videoOk = false;
        if (_playing) _playEnd = Time.time + 30f;
    }

    /// <summary>Walk up and a random song starts; another follows if you stay; walk away and it stops.</summary>
    void UpdateMusic(Vector3 me)
    {
        Vector3 d = transform.position - me;
        bool sameFloor = Mathf.Abs(d.y) < 3f;
        d.y = 0f;
        float dist = d.magnitude;
        if (!_musicNear && sameFloor && dist < musicRange) { _musicNear = true; PlaySong(); }
        else if (_musicNear && (!sameFloor || dist > musicRange + 1.5f)) { _musicNear = false; music.Stop(); }
        else if (_musicNear && !music.isPlaying) PlaySong();
    }

    void PlaySong()
    {
        int n = musicClips.Length;
        int i = Random.Range(0, n);
        if (n > 1 && i == _lastSong) i = (i + 1 + Random.Range(0, n - 1)) % n;
        _lastSong = i;
        music.clip = musicClips[i];
        music.Play();
    }

    // No per-frame Update (each one costs every client something, and there are ~100 of these): a 4 Hz tick for
    // the checks, and a per-frame loop only while something actually moves (the orbiting sphere, a flickering TV).
    private bool _frameLoop;

    void Start()
    {
        SendCustomEventDelayedSeconds(nameof(_Tick), Random.Range(0.05f, 0.3f));
        if (mode == ORBIT) StartFrames();
    }

    private void StartFrames()
    {
        if (_frameLoop) return;
        _frameLoop = true;
        SendCustomEventDelayedFrames(nameof(_Frame), 1);
    }

    public void _Frame()
    {
        bool again = false;
        if (mode == ORBIT && orb != null)
        {
            // it circles endlessly with no visible means of propulsion; only animated when someone is near enough to see
            if (!_orbInit) { _orbInit = true; _orbCentre = orb.localPosition; }
            float a = Time.time * 0.35f;
            orb.localPosition = _orbCentre + new Vector3(Mathf.Cos(a) * 1.4f, 0f, Mathf.Sin(a) * 1.4f);
            orb.localRotation = Quaternion.Euler(0f, Time.time * 20f, 0f);
            again = true;
        }
        if (mode == TV && _playing && screen != null)
        {
            if (Time.time > _playEnd) { _playing = false; screen.sharedMaterial = screenOff; }
            else
            {
                again = true;
                if (!_videoOk && Time.time > _nextFlicker)
                {
                    _nextFlicker = Time.time + Random.Range(0.05f, 0.4f);
                    screen.sharedMaterial = Random.value < 0.6f ? screenA : screenB;
                }
            }
        }
        if (!again) { _frameLoop = false; return; }
        // far away: nobody can see it, so the loop slows to the tick rate
        VRCPlayerApi lpf = Networking.LocalPlayer;
        if (lpf != null && (lpf.GetPosition() - transform.position).sqrMagnitude > 900f) SendCustomEventDelayedSeconds(nameof(_Frame), 0.5f);
        else SendCustomEventDelayedFrames(nameof(_Frame), 1);
    }

    public void _Tick()
    {
        SendCustomEventDelayedSeconds(nameof(_Tick), 0.25f);
        if (mode == ORBIT && orb != null && _orbInit) OrbitPull();
        _TickBody();
    }

    private void _TickBody()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (music != null && musicClips != null && musicClips.Length > 0 && lp != null) UpdateMusic(lp.GetPosition());
        SCPPlayer p = Me();
        if (p == null || lp == null || !p.CanBeHurt() || p.role == SCPPlayer.ROLE_SCP) { _compel = 0f; return; }
        Vector3 me = lp.GetPosition();

        bool shielded = p.Shielded();
        if (mode == COMPEL && hazard != null && shielded) _compel = 0f;
        else if (mode == COMPEL && hazard != null)
        {
            Vector3 d = hazard.position - me;
            d.y = 0f;
            if (d.magnitude < hazardRange)
            {
                _compel += 0.25f;
                p.StartEffect("slow", 1f);
                if (_compel >= 6f)
                {
                    _compel = 0f;
                    if (scpId == "140")
                    {
                        // SCP-140 doesn't kill: the blood rewrites history, and you're left bleeding and sick
                        p.Damage(40, deathCause);
                        p.StartEffect("slow", 30f);
                        p.ShowFor(Head() + "<color=#ff6060>Your blood soaks into the page. New lines of the Daevas' history write themselves.</color>\n<size=70%>Somewhere, the world is a little worse. You feel sick and paranoid.</size>", 6f);
                        return;
                    }
                    p.Die(deathCause);
                    return;
                }
                p.ShowFor("<color=#ff6060>" + (scpId == "140" ? "You feel compelled to write in it, in your own blood..." : "You feel compelled to finish the composition...") + "</color>\n<b>" + Mathf.CeilToInt(6f - _compel) + "</b>  <size=70%>Walk away!</size>", 1f);
            }
            else _compel = 0f;
        }
        else if (mode == GRAVITY && hazard != null)
        {
            Vector3 d = hazard.position - (me + Vector3.up * 1.0f);
            if (Mathf.Abs(d.y) < 3f)
            {
                float dist = d.magnitude;
                if (dist < hazardRange && p.Tethered())
                {
                    if (dist < 1.6f) p.StartEffect("slow", 0.6f);      // still twice as heavy, but nothing is dragged in
                }
                else if (dist < hazardRange)
                {
                    // the pull: gentle at 3 m, and close up your weight doubles
                    Vector3 dir = d / Mathf.Max(dist, 0.01f);
                    dir.y = 0f;
                    lp.SetVelocity(lp.GetVelocity() + dir * 1.2f * (1f - dist / hazardRange));
                    if (dist < 1.6f) p.StartEffect("slow", 0.6f);
                    if (dist < 1.1f) Swallow(p, false);
                    else if (Time.time > _nextPull)
                    {
                        _nextPull = Time.time + 5f;
                        p.ShowFor("<color=#b0b0c0>You feel a pull toward the sphere. " + (dist < 1.6f ? "You feel twice as heavy." : "Loose things around you tug toward it.") + "</color>", 2f);
                    }
                }
            }
        }
        else if (mode == COOKOUT)
        {
            // staff are to stay well away: linger near him and you're invited in
            Vector3 d = transform.position - me;
            if (Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude < hazardRange)
            {
                _linger += 0.25f;
                if (_linger >= 10f) { _linger = 0f; p.VisitCookout(); }
                else if (_linger >= 5f) p.ShowFor("<color=#e0a060>You smell sweet, smoky meat. He's looking at you like you might be hungry.</color>", 1f);
            }
            else _linger = 0f;
        }
        else if (mode == POD && hazard != null)
        {
            Vector3 d = hazard.position - me;
            d.y = 0f;
            if (d.magnitude < hazardRange) p.SendToLivingRoom();
        }
        else if (mode == TV && _playing && !_shaken && screen != null)
        {
            if (Vector3.Distance(screen.transform.position, me) < 5f && Time.time - _playStart > 15f && !shielded)
            {
                _shaken = true;
                p.StartEffect("slow", 20f);
                p.ShowFor(Head() + "\"They're coming,\" he says, still talking as the last of him is cut away.\n<color=#c0a080>You are badly shaken.</color>", 6f);
            }
        }
    }
}

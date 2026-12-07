using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Everything about *you*: your role (Foundation staff or Class-D), dying and respawning,
/// SCP-049's Pestilence, SCP-106's pocket dimension, the message display in front of your
/// eyes, your personal siren/message settings, and the effects of things you eat, drink or carry
/// (SCP-294's drinks, SCP-261's snacks, SCP-458's pizza, SCP-714's ring...). Nothing here is synced.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPPlayer : UdonSharpBehaviour
{
    public SCPFacility facility;
    public SCPNav nav;
    public Transform hud;               // follows your head
    public TextMeshPro hudText;         // messages
    public TextMeshPro hudStatus;       // infection countdown, etc.
    public TextMeshPro hudTask;         // your department task (SCPDuty)
    public Transform lobbySpawn, medicalSpawn;   // lobbySpawn: the Personnel Intake room, where everyone joins
    public Transform[] roleSpawns;                // indexed by role (Class-D uses classDSpawns, Medical uses medicalSpawn)
    public Transform[] classDSpawns;
    public Transform pocketArrive, pocketEscape;
    public Transform maskArrive;        // SCP-1499-1, where SCP-1499's gas mask takes you
    public Transform livingArrive;      // inside SCP-002: the fleshy living room
    public Transform cookoutArrive;     // SCP-106-J's cookout dimension
    public LineRenderer tetherLine;     // the safety line, when you're clipped in (SCPTether)
    public AudioSource deathSound, stingSound;

    [HideInInspector] public bool classD;
    [HideInInspector] public int role;            // 0 = not chosen yet, see RoleName

    public const int ROLE_NONE = 0, ROLE_CLASSD = 1, ROLE_SCIENTIST = 2, ROLE_SECURITY = 3, ROLE_MTF = 4,
                     ROLE_MEDICAL = 5, ROLE_ENGINEER = 6, ROLE_DIRECTOR = 7, ROLE_SCP = 8;
    [HideInInspector] public bool sirenMuted;
    [HideInInspector] public bool hudHidden;
    [HideInInspector] public string taskLine = "";   // set by SCPDuty
    [HideInInspector] public int ability = -1;      // the SCP role's power, picked at random (see AB_NAME)
    [HideInInspector] public bool infected;
    [HideInInspector] public bool inPocket;
    [HideInInspector] public int pocketGoodExit;
    [HideInInspector] public int health = 100;     // guns (and SCP-207) hurt; SCPs still kill outright
    [HideInInspector] public bool inMask;
    [HideInInspector] public bool inLiving;       // inside SCP-002, until it finishes with you
    [HideInInspector] public bool inCookout;      // a guest at SCP-106-J's cookout
    private float _cookEnd, _nextCookLine;
    private bool _coat;
    private SCPTether _tether;
    [HideInInspector] public bool petrified;      // SCP-1120 touched you: paralysed, turning to stone
    private float _stoneEnd, _stoneLen, _nextStoneLine;
    private string _stoneCause = "";

    private string _infectCause = "the Pestilence (SCP-049)";
    private float _msgUntil, _infectEnd, _safeUntil, _nextZoneCheck, _pillCooldown;
    private float _lastHurt, _nextRegen, _maskEnd, _hauntEnd, _nextHaunt, _livingEnd, _nextLivingLine;
    private Vector3 _maskReturn;
    private Quaternion _maskReturnRot;
    private string _zone = "";
    private int _lastDeathFrame;

    // effects: one movement effect at a time ("speed", "jump", "slow"), plus SCP-714 while held
    private string _effect = "";
    private float _effectEnd, _sleepEnd, _nextRingCheck;
    private bool _ring, _sleeping;
    private float _amnesiaEnd;
    private float _baseWalk = 2f, _baseRun = 4f, _baseStrafe = 2f, _baseJump = 3f, _appliedMove = -1f, _appliedJump = -1f;

    void Start()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp != null)
        {
            // SDK3 worlds start with jumping off (impulse 0) unless the world turns it on, so set the
            // movement ourselves: VRChat's usual walk 2, run 4, strafe 2, jump 3 (or more, if already higher)
            _baseWalk = Mathf.Max(lp.GetWalkSpeed(), 2f);
            _baseRun = Mathf.Max(lp.GetRunSpeed(), 4f);
            _baseStrafe = Mathf.Max(lp.GetStrafeSpeed(), 2f);
            _baseJump = Mathf.Max(lp.GetJumpImpulse(), 3f);
            lp.SetWalkSpeed(_baseWalk);
            lp.SetRunSpeed(_baseRun);
            lp.SetStrafeSpeed(_baseStrafe);
            lp.SetJumpImpulse(_baseJump);
        }
        if (hudText != null) hudText.text = "";
        if (hudStatus != null) hudStatus.text = "";
    }

    // ------------------------------------------------------------------ messages

    public void Show(string msg) { ShowFor(msg, 5f); }

    public void ShowFor(string msg, float seconds)
    {
        if (hudText == null) return;
        hudText.text = msg;
        _msgUntil = Time.time + seconds;
    }

    void LateUpdate()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null || hud == null) return;

        string status = "";
        if (infected)
        {
            float left = _infectEnd - Time.time;
            if (left <= 0f) { infected = false; Die(_infectCause); }
            else status = Amnesic() ? "<color=#ff6060>INFECTED: take an SCP-500 pill. You can't remember how long you have.</color>"
                                    : "<color=#ff6060>INFECTED: take an SCP-500 pill  " + Mathf.CeilToInt(left) + " s</color>";
        }
        if (inPocket) status = "<color=#c08060>SCP-106's pocket dimension: pick an exit</color>";
        if (petrified)
        {
            float left = _stoneEnd - Time.time;
            if (left <= 0f) { petrified = false; Die(_stoneCause); }
            else
            {
                // soles to crown, like the article says
                float f = 1f - left / _stoneLen;
                string part = f < 0.2f ? "your feet" : (f < 0.4f ? "your legs" : (f < 0.6f ? "your hips and stomach" : (f < 0.8f ? "your chest and arms" : "your neck and face")));
                status = "<color=#b0a090>PARALYSED - turning to stone: " + part + "  " + Mathf.CeilToInt(left) + " s</color>";
                if (Time.time > _nextStoneLine)
                {
                    _nextStoneLine = Time.time + 20f;
                    string[] h = new string[] { "You can't move a muscle. The rock creeps upward.", "It burns, then it goes numb, then it's stone.",
                                                "You can still move your eyes. That's almost worse.", "Grey crust spreads across your skin like frost." };
                    ShowFor("<color=#c0b0a0>" + h[Random.Range(0, h.Length)] + "</color>", 5f);
                }
            }
        }
        UpdateEffects(lp);
        UpdateHealth();
        UpdateTether(lp);
        if (inMask)
        {
            if (Time.time > _maskEnd) LeaveMask();
            else if (status == "") status = "<color=#9090c0>SCP-1499-1: back in " + Mathf.CeilToInt(_maskEnd - Time.time) + " s (or use the mask again)</color>";
        }
        if (inLiving)
        {
            float left = _livingEnd - Time.time;
            if (left <= 0f) { inLiving = false; _safeUntil = 0f; Die("SCP-002 (you became part of the furniture)"); }
            else
            {
                status = "<color=#d05050>Inside SCP-002  " + Mathf.CeilToInt(left) + " s</color>";
                if (Time.time > _nextLivingLine)
                {
                    _nextLivingLine = Time.time + 5f;
                    string[] h = new string[] { "The walls are warm. They're breathing.", "The chair is soft. Too soft. It feels like skin.",
                                                "There's no door behind you any more.", "The lamp has a pulse.", "The carpet is moving under your feet." };
                    ShowFor("<color=#e07070>" + h[Random.Range(0, h.Length)] + "</color>", 4f);
                }
            }
        }
        if (inCookout)
        {
            float left = _cookEnd - Time.time;
            if (left <= 0f) LeaveCookout();
            else
            {
                status = "<color=#e0a060>A guest at SCP-106-J's cookout  " + Mathf.CeilToInt(left) + " s</color>";
                if (Time.time > _nextCookLine)
                {
                    _nextCookLine = Time.time + 7f;
                    string[] h = new string[] { "He hands you a hamburger on a paper plate. \"Eat up, you're a growing kid.\"",
                                                "\"So how's school? Work? Life? Talk to me.\" He flips a hot dog.",
                                                "He throws you a football. You catch it. He looks genuinely proud of you.",
                                                "There are endless patio chairs and paper plates. Nobody ever seems to leave.",
                                                "\"You want a chicken sandwich too? You want a chicken sandwich too.\"",
                                                "Everything you touch has grill marks and a thick brown sauce on it now." };
                    ShowFor("<color=#f0c080>" + h[Random.Range(0, h.Length)] + "</color>", 6f);
                }
            }
        }
        if (Time.time < _hauntEnd && Time.time > _nextHaunt)
        {
            _nextHaunt = Time.time + Random.Range(6f, 12f);
            string[] h = new string[] { "Something tall is standing at the edge of your vision.", "You hear a cowbell. Nobody is ringing it.",
                                        "It's in the corner of the room. Don't look.", "It's standing over you. It doesn't move." };
            ShowFor("<color=#b090b0>" + h[Random.Range(0, h.Length)] + "</color>", 3f);
            StartEffect("slow", 4f);
        }
        if (health < 100) status = "<color=" + (health < 35 ? "#ff5050" : "#ffd040") + ">HP " + health + "</color>" + (status != "" ? "   " + status : "");
        if (status == "" && Amnesic()) status = "<color=#a0a0ff>AMN-C227: you can't hold on to your memories  " + Mathf.CeilToInt(_amnesiaEnd - Time.time) + " s</color>";
        if (status == "" && _effect != "") status = EffectText() + "  " + Mathf.CeilToInt(_effectEnd - Time.time) + " s";
        if (status == "" && role == ROLE_SCP && ability >= 0) status = AbilityStatus();
        else if (status == "" && _ring) status = "<color=#7fd39a>SCP-714: drowsy, but protected from infection</color>";
        if (hudStatus != null && hudStatus.text != status) hudStatus.text = status;
        if (hudText != null && hudText.text != "" && Time.time > _msgUntil) hudText.text = "";

        if (hudTask != null && hudTask.text != taskLine) hudTask.text = taskLine;
        bool show = !hudHidden && ((hudText != null && hudText.text != "") || status != "" || taskLine != "");
        if (hud.gameObject.activeSelf != show) hud.gameObject.SetActive(show);
        if (show)
        {
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            hud.SetPositionAndRotation(head.position + head.rotation * new Vector3(0f, -0.12f, 0.75f), head.rotation);
        }

        if (Time.time > _nextZoneCheck && nav != null)
        {
            _nextZoneCheck = Time.time + 0.5f;
            int room = nav.RoomAt(lp.GetPosition());
            string zone = nav.RoomZone(room);
            if (zone != "" && zone != _zone)
            {
                bool first = _zone == "";
                _zone = zone;
                if (!first && Time.time > _msgUntil - 3f) ShowFor("<size=80%>Now entering</size>\n<b>" + ZoneName(zone) + "</b>", 2.5f);
            }
        }
    }

    public string ZoneName(string z)
    {
        if (Amnesic()) return "???  <size=70%>(you can't remember where you are)</size>";
        if (z == "EZ") return "Entrance Zone";
        if (z == "LCZ") return "Light Containment Zone";
        if (z == "HCZ") return "Heavy Containment Zone";
        if (z == "SHCZ") return "<color=#ff4040>Super Heavy Containment Zone</color>";
        if (z == "UHCZ") return "<color=#c060ff>Ultra Heavy Containment Zone</color>";
        if (z == "PRISON") return "Class-D Containment Zone";
        if (z == "PD" || z == "D1499" || z == "D002") return "???";
        if (z == "INTAKE") return "Personnel Intake";
        return z;
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Eat or drink something. effect: speed | jump | slow | sleep | cure | warm.</summary>
    public void Consume(string effect, string what)
    {
        string msg = "You have " + what + ".";
        if (effect == "speed") { StartEffect("speed", 45f); msg += "\n<color=#ffd040>You feel wired: you run faster.</color>"; }
        else if (effect == "jump") { StartEffect("jump", 45f); msg += "\n<color=#80d0ff>You feel light: you jump higher.</color>"; }
        else if (effect == "slow") { StartEffect("slow", 20f); msg += "\n<color=#c0a080>Your legs feel like lead.</color>"; }
        else if (effect == "sleep") { Sleep(5f); msg += "\n<color=#a0a0ff>You suddenly feel very sleepy...</color>"; }
        else if (effect == "cure") { Heal(); msg += "\n<color=#60ff60>You feel completely healthy.</color>"; }
        else if (effect == "butter")
        {
            // SCP-123-J: tastes exactly like butter. Side effects: shock, paranoia, or a healthier lifestyle
            float r = Random.value;
            msg = "You have " + what + ". <b>You can't believe it's not butter!</b>";
            if (r < 0.2f) { Sleep(3f); msg += "\n<color=#a0a0ff>You're told it's vegetable oil. You go into shock.</color>"; }
            else if (r < 0.35f) { _hauntEnd = Time.time + 30f; _nextHaunt = Time.time + 3f; msg += "\n<color=#b090b0>If that wasn't butter... what else have they been lying about?</color>"; }
            else { health = 100; msg += "\n<color=#60ff60>A healthier lifestyle: your cholesterol is down and your wounds are healed.</color>"; }
        }
        else if (effect == "boost") { StartEffect("boost", 30f); msg += "\n<color=#ff9040>Your heart pounds. You're incredibly fast... and it hurts.</color>"; }
        else if (effect == "heal") { HealHp(); msg += "\n<color=#60ff60>You feel completely better.</color>"; }
        else if (effect == "haunt") { Haunt(); msg += "\n<color=#b090b0>Something feels very wrong.</color>"; }
        else if (effect == "amnesia") { Amnesia(30f); }
        else if (effect == "protect") { Protect(20f); msg += "\n<color=#ffe080>For 20 seconds, nothing can hurt you.</color>"; }
        else if (effect == "die") { Die("Ate " + what); return; }
        else if (effect.StartsWith("damage:"))
        {
            int n = 20;
            int.TryParse(effect.Substring(7), out n);
            ShowFor(msg + "\n<color=#ff6060>That was a mistake.</color>", 5f);
            Damage(n, "Ate " + what);
            return;
        }
        else msg += "\nIt's warm and comforting.";
        ShowFor(msg, 5f);
        if (effect == "boost") Damage(15, "SCP-207");
    }

    // ------------------------------------------------------------------ health (guns)

    /// <summary>Damage from a gun (or SCP-207). At 0 HP you die.</summary>
    public void Damage(int amount, string cause)
    {
        if (!CanBeHurt() || amount <= 0) return;
        health -= amount;
        _lastHurt = Time.time;
        if (health <= 0) { Die(cause); return; }
        if (stingSound != null && amount >= 10) stingSound.Play();
        if (Time.time > _msgUntil - 4f) ShowFor("<color=#ff5050>-" + amount + " HP</color>  <size=70%>(" + cause + ")</size>", 1.2f);
    }

    /// <summary>SCP-122: nothing can hurt you for a while.</summary>
    public void Protect(float seconds)
    {
        if (Time.time + seconds > _safeUntil) _safeUntil = Time.time + seconds;
    }

    public void HealHp()
    {
        health = 100;
        Heal();
    }

    private void UpdateHealth()
    {
        if (health >= 100 || Time.time - _lastHurt < 8f || Time.time < _nextRegen) return;
        _nextRegen = Time.time + 0.5f;
        health++;
    }

    /// <summary>Ammo crate: refills the guns in your hands.</summary>
    public void RefillAmmo()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        int n = 0;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            SCPGun g = pk.GetComponent<SCPGun>();
            if (g == null) continue;
            g.Refill();
            n++;
        }
        Show(n > 0 ? "Ammo refilled." : "Hold a gun and press the ammo crate to refill it.");
    }

    /// <summary>Is your mind shielded (SCP-148, the Telekill helmet, in your hands)?</summary>
    public bool Shielded() { return HeldItem("telekill") != null; }

    // ------------------------------------------------------------------ SCP-1499 and SCP-513

    public void UseMask()
    {
        if (inMask) { LeaveMask(); return; }
        if (maskArrive == null || inPocket) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        _maskReturn = lp.GetPosition();
        _maskReturnRot = lp.GetRotation();
        inMask = true;
        _maskEnd = Time.time + 30f;
        lp.TeleportTo(maskArrive.position, maskArrive.rotation);
        ShowFor("You put on SCP-1499. The facility is gone.\nA dark plain, huge black buildings, and tall figures that turn to look at you.", 6f);
    }

    /// <summary>SCP-106-J pulls you into his cookout dimension: a suburban lawn, a grill and endless food. He lets you go eventually.</summary>
    public void VisitCookout()
    {
        if (inCookout || inMask || inPocket || inLiving || cookoutArrive == null) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        _maskReturn = lp.GetPosition();
        _maskReturnRot = lp.GetRotation();
        inCookout = true;
        infected = false;
        _cookEnd = Time.time + 45f;
        _nextCookLine = Time.time + 6f;
        lp.TeleportTo(cookoutArrive.position, cookoutArrive.rotation);
        ShowFor("<color=#f0c080>A hand covered in marinade pulls you through the grill smoke.</color>\nFreshly mowed lawns, folding chairs, a grill. \"Glad you could make it! Hungry?\"", 7f);
    }

    private void LeaveCookout()
    {
        if (!inCookout) return;
        inCookout = false;
        health = 100;
        StartEffect("speed", 45f);
        Networking.LocalPlayer.TeleportTo(_maskReturn, _maskReturnRot);
        ShowFor("You stumble out of a stove, full, a little sauced, and somehow wiser about life.\n<color=#ffd040>Fully healed, and you've got energy to burn (faster for a while).</color>", 6f);
    }

    // ------------------------------------------------------------------ safety tethers (SCP-123, SCP-1960-J)

    /// <summary>Clipped in to a safety tether: pulls can't drag you, and SCP-123 can't take what you hold.</summary>
    public bool Tethered() { return _tether != null; }

    public void ToggleTether(SCPTether t)
    {
        if (_tether == t) { Unclip("You unclip from the safety tether."); return; }
        _tether = t;
        if (tetherLine != null) tetherLine.enabled = true;
        ShowFor("<color=#ffd040>You clip your harness to the safety tether.</color>\nThe pull can't drag you now, and nothing gets torn out of your hands. " +
                "The line is " + Mathf.RoundToInt(t.length) + " m long.\n<size=70%>Press the anchor again to unclip. Walking out of reach unclips you.</size>", 6f);
    }

    private void Unclip(string msg)
    {
        _tether = null;
        if (tetherLine != null) tetherLine.enabled = false;
        if (msg != "") ShowFor(msg, 3f);
    }

    private void UpdateTether(VRCPlayerApi lp)
    {
        if (_tether == null) return;
        Vector3 anchor = _tether.transform.position;
        Vector3 hip = lp.GetPosition() + Vector3.up * 0.95f;
        Vector3 d = hip - anchor;
        float dist = d.magnitude;
        if (dist > _tether.length + 3f) { Unclip("Your tether unclips."); return; }     // teleported, or left the cell
        if (dist > _tether.length)
        {
            // the line is taut: it holds you back
            Vector3 back = -d / dist;
            Vector3 v = lp.GetVelocity();
            float outward = Vector3.Dot(v, -back);
            if (outward > 0f) v += back * outward;
            lp.SetVelocity(v + back * (dist - _tether.length) * 4f);
        }
        if (tetherLine != null)
        {
            // a little slack when it isn't taut
            Vector3 mid = (anchor + hip) * 0.5f + Vector3.down * Mathf.Max(0f, (_tether.length - dist) * 0.25f);
            tetherLine.SetPosition(0, anchor);
            tetherLine.SetPosition(1, mid);
            tetherLine.SetPosition(2, hip);
        }
    }

    public void LeaveMask()
    {
        if (!inMask) return;
        inMask = false;
        Networking.LocalPlayer.TeleportTo(_maskReturn, _maskReturnRot);
        Show("You take off SCP-1499. You're back where you were.");
    }

    public void Haunt()
    {
        _hauntEnd = Time.time + 60f;
        _nextHaunt = Time.time + 3f;
        ShowFor("The cowbell rings with a dull, hollow clank.\n<color=#b090b0>You have the feeling you're being watched.</color>", 5f);
    }

    /// <summary>SCP-939's breath (AMN-C227): memory loss while exposed, and for a while after.</summary>
    public void Amnesia(float seconds)
    {
        bool was = Amnesic();
        if (Time.time + seconds > _amnesiaEnd) _amnesiaEnd = Time.time + seconds;
        if (!was) ShowFor("<color=#a0a0ff>A damp, sweet breath on your neck.\nWhere... where are you? What were you doing?</color>", 4f);
    }

    public bool Amnesic() { return Time.time < _amnesiaEnd; }

    public void StartEffect(string effect, float seconds)
    {
        _effect = effect;
        _effectEnd = Time.time + seconds;
    }

    /// <summary>Cures the Pestilence and any bad effect.</summary>
    public void Heal()
    {
        infected = false;
        if (_effect == "slow") _effect = "";
        if (_sleeping) _sleepEnd = 0f;
    }

    public void Sleep(float seconds)
    {
        _sleepEnd = Time.time + seconds;
    }

    private string EffectText()
    {
        if (_effect == "speed") return "<color=#ffd040>Wired: faster running</color>";
        if (_effect == "jump") return "<color=#80d0ff>Light on your feet: higher jumps</color>";
        if (_effect == "slow") return "<color=#c0a080>Shaken: slowed down</color>";
        if (_effect == "boost") return "<color=#ff9040>SCP-207: very fast</color>";
        return "";
    }

    private void UpdateEffects(VRCPlayerApi lp)
    {
        if (_effect != "" && Time.time > _effectEnd) _effect = "";
        if (Time.time > _nextRingCheck)
        {
            _nextRingCheck = Time.time + 0.5f;
            _ring = HeldItem("ring") != null;
            bool coat = HeldItem("coat") != null;
            if (coat && !_coat) ShowFor("<color=#c0a070>You put on SCP-018-J.</color> Everyone now sees one perfectly normal, very tall adult.\n<size=70%>You feel stronger and quicker. (Nobody should serve you alcohol.)</size>", 6f);
            _coat = coat;
        }
        float move = _effect == "speed" ? 1.6f : (_effect == "boost" ? 2.1f : (_effect == "slow" ? 0.5f : 1f));
        if (_ring) move *= 0.6f;
        float jump = _effect == "jump" ? 2f : 1f;
        if (_coat) { move *= 1.35f; jump *= 1.5f; }
        if (move != _appliedMove)
        {
            _appliedMove = move;
            lp.SetWalkSpeed(_baseWalk * move);
            lp.SetRunSpeed(_baseRun * move);
            lp.SetStrafeSpeed(_baseStrafe * move);
        }
        if (jump != _appliedJump)
        {
            _appliedJump = jump;
            lp.SetJumpImpulse(_baseJump * jump);
        }
        bool sleep = Time.time < _sleepEnd || petrified;
        if (sleep != _sleeping)
        {
            _sleeping = sleep;
            lp.Immobilize(sleep);
        }
    }

    // ------------------------------------------------------------------ roles and buttons

    public string RoleName(int r)
    {
        if (r == ROLE_CLASSD) return "Class-D Personnel";
        if (r == ROLE_SCIENTIST) return "Researcher";
        if (r == ROLE_SECURITY) return "Security Officer";
        if (r == ROLE_MTF) return "MTF Operative";
        if (r == ROLE_MEDICAL) return "Medical Staff";
        if (r == ROLE_ENGINEER) return "Containment Engineer";
        if (r == ROLE_DIRECTOR) return "Site Director";
        if (r == ROLE_SCP) return "SCP (anomalous entity)";
        return "Unassigned";
    }

    // the Personnel Intake kiosks
    public void RoleClassD() { ChooseRole(ROLE_CLASSD); }
    public void RoleScientist() { ChooseRole(ROLE_SCIENTIST); }
    public void RoleSecurity() { ChooseRole(ROLE_SECURITY); }
    public void RoleMTF() { ChooseRole(ROLE_MTF); }
    public void RoleMedical() { ChooseRole(ROLE_MEDICAL); }
    public void RoleEngineer() { ChooseRole(ROLE_ENGINEER); }
    public void RoleDirector() { ChooseRole(ROLE_DIRECTOR); }
    public void RoleScp() { ChooseRole(ROLE_SCP); }

    /// <summary>Lobby button: back to Personnel Intake to pick another role.</summary>
    public void ChangeRole()
    {
        if (role == ROLE_SCP && facility != null) facility.ReleaseBadge();
        role = ROLE_NONE;
        classD = false;
        if (lobbySpawn != null) Networking.LocalPlayer.TeleportTo(lobbySpawn.position, lobbySpawn.rotation);
        Show("Back at <b>Personnel Intake</b>. Pick a new role.");
    }

    public void ChooseRole(int r)
    {
        if (facility != null)
        {
            if (r == ROLE_SCP) { facility.ClaimBadge(); RollAbility(); }
            else if (role == ROLE_SCP) facility.ReleaseBadge();
        }
        role = r;
        classD = r == ROLE_CLASSD;
        Transform t = RoleSpawn();
        if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        string msg = "You are now: <b>" + RoleName(r) + "</b>";
        if (r == ROLE_CLASSD) msg += " D-" + (9000 + Networking.LocalPlayer.playerId) + ".\nWait for staff to escort you to testing... or wait for a breach.";
        else if (r == ROLE_SCIENTIST) msg += ".\nThe SCPs are through Checkpoint A.";
        else if (r == ROLE_SECURITY) msg += ".\nGuns are in the Armory next door.";
        else if (r == ROLE_MTF) msg += ".\nStun guns are here. Guns: the Security Armory. Go recontain things.";
        else if (r == ROLE_MEDICAL) msg += ".\nMedkits are on the table. People who die wake up here.";
        else if (r == ROLE_ENGINEER) msg += ".\nSCP-096's head bag is here.";
        else if (r == ROLE_DIRECTOR) msg += ".\nThe site controls are on the wall.";
        else if (r == ROLE_SCP) msg += ".\nYou start in <b>Anomalous Personnel Holding</b> (Joke Wing). The other SCPs won't hurt you; guns still can.\n" +
                                       "Your power: <b>" + AB_NAME[ability] + "</b>: " + AB_TEXT[ability] + "\n" +
                                       "Use it: <b>F</b> (desktop) or <b>double-tap the trigger</b> with empty hands (VR).";
        int lvl = RoleLevel(r);
        msg += "\n" + (lvl >= 5 ? "Clearance: <b>ALL ACCESS</b> (Level 5, even through a lockdown)"
                     : lvl > 0 ? "Clearance: <b>Level " + lvl + "</b>" : "Clearance: <b>none</b>");
        msg += "\n<size=70%>Your department's tasks show under your messages. You'll respawn here.</size>";
        ShowFor(msg, 8f);
    }

    /// <summary>Where your role spawns and respawns. Before choosing a role: Personnel Intake.</summary>
    public Transform RoleSpawn()
    {
        if (role == ROLE_NONE) return lobbySpawn;
        if (role == ROLE_CLASSD) return ClassDSpawn();
        if (role == ROLE_MEDICAL) return medicalSpawn;
        if (roleSpawns != null && role < roleSpawns.Length && roleSpawns[role] != null) return roleSpawns[role];
        return medicalSpawn;
    }

    public void ToggleSiren()
    {
        sirenMuted = !sirenMuted;
        Show(sirenMuted ? "Siren muted (just for you)." : "Siren on.");
    }

    public void ToggleHud()
    {
        hudHidden = !hudHidden;
        if (hudHidden && hud != null) hud.gameObject.SetActive(false);
    }

    private Transform ClassDSpawn()
    {
        if (classDSpawns == null || classDSpawns.Length == 0) return medicalSpawn;
        return classDSpawns[Random.Range(0, classDSpawns.Length)];
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        inPocket = false;
        inMask = false;
        inLiving = false;
        if (role != ROLE_NONE)
        {
            Transform t = RoleSpawn();
            if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        }
    }

    // ------------------------------------------------------------------ the SCP role's power

    private string[] AB_NAME = {
        "SCP-173: Snap", "SCP-106: Corrode", "SCP-049: The Cure", "SCP-939: Breath", "SCP-096: Rage",
        "SCP-999: Tickle", "SCP-682: Adapt", "SCP-650: Behind You", "SCP-1120: Stone Touch", "SCP-457: Burn",
        "SCP-513: Cowbell", "SCP-207: Rush", "SCP-2006: Too Spooky" };
    private string[] AB_TEXT = {
        "kill the nearest person within 2.5 m, unless they're looking at you",
        "drag the nearest person within 2.5 m into the pocket dimension",
        "give the nearest person within 2 m the Pestilence (45 s to find SCP-500)",
        "everyone within 6 m forgets things (amnesia) for 25 s",
        "scream: you're very fast for 12 s, and everyone within 15 m is shaken",
        "a hug: heal yourself and everyone within 4 m",
        "nothing can hurt you for 20 s",
        "appear right behind the nearest person within 25 m",
        "the nearest person within 2 m starts turning to stone",
        "burn everyone within 3 m (35 damage)",
        "everyone within 8 m is haunted for a minute",
        "you're very fast for 20 s",
        "everyone within 6 m is frightened and slowed for 8 s" };
    private float[] AB_COOL = { 25f, 45f, 30f, 30f, 60f, 20f, 60f, 30f, 60f, 20f, 45f, 40f, 25f };
    private float _abilityReady, _lastTrigger;

    public void RollAbility()
    {
        int a = Random.Range(0, AB_NAME.Length);
        if (a == ability) a = (a + 1) % AB_NAME.Length;
        ability = a;
        _abilityReady = 0f;
    }

    /// <summary>The holding cell's console: a different power.</summary>
    public void RerollAbility()
    {
        if (role != ROLE_SCP) { Show("Only for the SCP role."); return; }
        RollAbility();
        ShowFor("Your new power: <b>" + AB_NAME[ability] + "</b>\n" + AB_TEXT[ability], 6f);
    }

    private string AbilityStatus()
    {
        float left = _abilityReady - Time.time;
        return "<color=#d0a0ff>" + AB_NAME[ability] + "</color>  " + (left > 0f ? Mathf.CeilToInt(left) + " s" : "<b>READY</b> <size=80%>(F / double-tap trigger)</size>");
    }

    void Update()
    {
        if (role == ROLE_SCP && Input.GetKeyDown(KeyCode.F)) UseAbility();
    }

    public override void InputUse(bool value, VRC.Udon.Common.UdonInputEventArgs args)
    {
        if (!value || role != ROLE_SCP) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null || !lp.IsUserInVR()) return;
        if (lp.GetPickupInHand(VRC_Pickup.PickupHand.Left) != null || lp.GetPickupInHand(VRC_Pickup.PickupHand.Right) != null) return;
        if (Time.time - _lastTrigger < 0.45f) { _lastTrigger = 0f; UseAbility(); }
        else _lastTrigger = Time.time;
    }

    /// <summary>The nearest other player within range (on about the same floor), not another SCP.</summary>
    private VRCPlayerApi NearestOther(float range)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        VRCPlayerApi[] all = new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()];
        VRCPlayerApi.GetPlayers(all);
        Vector3 me = lp.GetPosition();
        VRCPlayerApi best = null;
        float bestD = range;
        for (int i = 0; i < all.Length; i++)
        {
            VRCPlayerApi pl = all[i];
            if (pl == null || !pl.IsValid() || pl.isLocal) continue;
            if (facility != null && facility.IsScpPlayer(pl)) continue;
            Vector3 d = pl.GetPosition() - me;
            if (Mathf.Abs(d.y) > 2.5f) continue;
            d.y = 0f;
            float m = d.magnitude;
            if (m < bestD) { bestD = m; best = pl; }
        }
        return best;
    }

    public void UseAbility()
    {
        if (role != ROLE_SCP || ability < 0) return;
        if (Time.time < _abilityReady) { Show(AB_NAME[ability] + " is recharging: " + Mathf.CeilToInt(_abilityReady - Time.time) + " s."); return; }
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null || facility == null) return;
        Vector3 me = lp.GetPosition();
        int a = ability;
        bool used = true;
        if (a == 0 || a == 1 || a == 2 || a == 8)
        {
            VRCPlayerApi t = NearestOther(a == 2 || a == 8 ? 2f : 2.5f);
            if (t == null) { Show("Nobody is close enough."); return; }
            used = facility.ScpStrike(a, t.playerId, me, 0f);
        }
        else if (a == 3) used = facility.ScpStrike(a, -1, me, 6f);
        else if (a == 4) { StartEffect("boost", 12f); facility.ScpStrike(a, -1, me, 15f); }
        else if (a == 5) { HealHp(); Heal(); facility.ScpStrike(a, -1, me, 4f); }
        else if (a == 6) Protect(20f);
        else if (a == 7)
        {
            VRCPlayerApi t = NearestOther(25f);
            if (t == null) { Show("Nobody is near enough to stand behind."); return; }
            Quaternion r = t.GetRotation();
            Vector3 tp = t.GetPosition();
            Vector3 back = r * Vector3.back;
            float dist = 1.0f;
            RaycastHit hit;
            if (Physics.Raycast(tp + Vector3.up, back, out hit, 1.2f, 1, QueryTriggerInteraction.Ignore)) dist = Mathf.Max(0.3f, hit.distance - 0.4f);
            lp.TeleportTo(tp + back * dist, r);
        }
        else if (a == 9) used = facility.ScpStrike(a, -1, me, 3f);
        else if (a == 10) used = facility.ScpStrike(a, -1, me, 8f);
        else if (a == 11) StartEffect("boost", 20f);
        else if (a == 12) used = facility.ScpStrike(a, -1, me, 6f);
        if (!used) { Show("Your power didn't work (you're not on the SCP roster yet). Try again in a moment."); facility.ClaimBadge(); return; }
        _abilityReady = Time.time + AB_COOL[a];
        if (stingSound != null) stingSound.Play();
        Show("<color=#d0a0ff>" + AB_NAME[a] + "</color>");
    }

    /// <summary>Another player playing an SCP used their power: does it reach us?</summary>
    public void ScpHit(int kind, int target, Vector3 pos, float radius, int fromId)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp == null || lp.playerId == fromId) return;
        if (target >= 0 && target != lp.playerId) return;
        Vector3 me = lp.GetPosition();
        if (target < 0 && ((me - pos).sqrMagnitude > radius * radius || Mathf.Abs(me.y - pos.y) > 3f)) return;
        VRCPlayerApi from = VRCPlayerApi.GetPlayerById(fromId);
        string who = from != null && from.IsValid() ? from.displayName : "an SCP";
        if (kind == 5) { HealHp(); Heal(); ShowFor("<color=#ffb0e0>" + who + " (as SCP-999) hugs you. You feel wonderful.</color>", 4f); return; }
        if (role == ROLE_SCP || !CanBeHurt()) return;            // SCPs don't hurt their own
        if (kind == 0)
        {
            // SCP-173 can't move while it's watched
            if (from != null && from.IsValid())
            {
                VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 to = from.GetPosition() + Vector3.up * 1.2f - head.position;
                if (Vector3.Angle(head.rotation * Vector3.forward, to) < 50f) { ShowFor("<color=#ffd040>" + who + " lunges... but you were looking right at it. It freezes.</color>", 4f); return; }
            }
            Die(who + " (as SCP-173: neck snapped)");
        }
        else if (kind == 1) SendToPocket();
        else if (kind == 2) Infect();
        else if (kind == 3) Amnesia(25f);
        else if (kind == 4) { StartEffect("slow", 4f); ShowFor("<color=#ff6060>A horrible scream. " + who + " (as SCP-096) is coming.</color>", 4f); }
        else if (kind == 8) Petrify(who + " (as SCP-1120)", 30f);
        else if (kind == 9) { Damage(35, who + " (as SCP-457)"); ShowFor("<color=#ff8040>" + who + " (as SCP-457) burns you!</color>", 3f); }
        else if (kind == 10) Haunt();
        else if (kind == 12) { StartEffect("slow", 8f); ShowFor("<color=#e080ff>" + who + " (as SCP-2006) is TOO SPOOKY. Your legs turn to jelly.</color>", 4f); }
        if (stingSound != null && kind != 4 && kind != 12) stingSound.Play();
    }

    // ------------------------------------------------------------------ clearance / held items

    /// <summary>Door clearance that comes with a role. There are no keycards: your role is your clearance.</summary>
    public static int RoleLevel(int r)
    {
        if (r == ROLE_DIRECTOR || r == ROLE_SCP) return 5;   // all access (an SCP goes where it likes)
        if (r == ROLE_MTF) return 4;
        if (r == ROLE_SECURITY || r == ROLE_ENGINEER) return 3;
        if (r == ROLE_SCIENTIST) return 2;
        if (r == ROLE_MEDICAL) return 1;
        return 0;                                 // Class-D, or no role yet
    }

    /// <summary>Your clearance: your role's, or 5 while you hold SCP-005 (the skeleton key).</summary>
    public int HeldLevel()
    {
        int best = RoleLevel(role);
        if (best >= 5) return best;
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            SCPItem key = pk.GetComponent<SCPItem>();
            if (key != null && key.itemType == "key") return 5;     // SCP-005 opens anything
        }
        return best;
    }

    /// <summary>The item of this type in your hands, or null.</summary>
    public SCPItem HeldItem(string type)
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            SCPItem it = pk.GetComponent<SCPItem>();
            if (it != null && it.itemType == type) return it;
        }
        return null;
    }

    // ------------------------------------------------------------------ dying, infection, the pocket dimension

    public bool CanBeHurt()
    {
        return Time.time > _safeUntil && !inPocket && !inMask && !inLiving && !inCookout;
    }

    public void Die(string cause)
    {
        if (Time.time < _safeUntil || Time.frameCount == _lastDeathFrame) return;
        _lastDeathFrame = Time.frameCount;
        _safeUntil = Time.time + 4f;
        infected = false;
        inPocket = false;
        _effect = "";
        _sleepEnd = 0f;
        _hauntEnd = 0f;
        health = 100;
        inMask = false;
        inLiving = false;
        inCookout = false;
        petrified = false;
        Unclip("");
        Transform t = RoleSpawn();
        if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        if (deathSound != null) deathSound.Play();
        ShowFor("<color=#ff4040><b>YOU DIED</b></color>\nKilled by " + cause + ".\n<size=70%>" +
                (role == ROLE_NONE ? "Back to Personnel Intake." : classD ? "Back to your cell, D-class." :
                 role == ROLE_MEDICAL ? "You wake up in the Medical Department." : "You wake up back at your post (" + RoleName(role) + ").") + "</size>", 6f);
    }

    /// <summary>SCP-1120's touch: paralysed where you stand, turning to stone from the soles up. No cure.</summary>
    public bool Petrify(string cause, float seconds)
    {
        if (petrified || !CanBeHurt()) return false;
        petrified = true;
        _stoneCause = cause;
        _stoneLen = seconds;
        _stoneEnd = Time.time + seconds;
        _nextStoneLine = Time.time + 8f;
        if (stingSound != null) stingSound.Play();
        ShowFor("<color=#c0b0a0>SCP-1120 grabs you. You can't move.</color>\nYour feet are going numb and grey. There's no cure.", 7f);
        return true;
    }

    /// <summary>An infection from a breached SCP (SCP-008, SCP-610): fatal in 45 s unless SCP-500 cures it.</summary>
    public void InfectWith(string scp, string text)
    {
        if (infected || !CanBeHurt()) return;
        infected = true;
        _infectCause = scp + " infection";
        _infectEnd = Time.time + 45f;
        if (stingSound != null) stingSound.Play();
        ShowFor("<color=#ff6060>" + text + "</color>\nTake an <b>SCP-500</b> pill (LCZ) within 45 seconds!", 7f);
    }

    public void Infect()
    {
        if (infected || !CanBeHurt()) return;
        _infectCause = "the Pestilence (SCP-049)";
        if (HeldItem("ring") != null) { Show("SCP-049 touches you, but nothing happens.\n<color=#7fd39a>SCP-714 protects you from the Pestilence.</color>"); return; }
        infected = true;
        _infectEnd = Time.time + 45f;
        if (stingSound != null) stingSound.Play();
        ShowFor("<color=#ff6060>SCP-049 touched you.</color>\n\"I sense the Pestilence in you.\"\nTake an <b>SCP-500</b> pill (LCZ) within 45 seconds!", 7f);
    }

    public void TakePill()
    {
        if (Time.time < _pillCooldown) { Show("You just took one. Wait a little."); return; }
        _pillCooldown = Time.time + 5f;
        if (infected)
        {
            infected = false;
            Show("<color=#60ff60>SCP-500 cured you.</color>\nThe Pestilence is gone.");
        }
        else Show("You take an SCP-500 pill. You feel perfectly healthy.");
    }

    /// <summary>SCP-002: you step through its door into a living room made of flesh. 20 seconds later you're furniture.</summary>
    public void SendToLivingRoom()
    {
        if (inLiving || !CanBeHurt()) return;
        if (livingArrive == null) { Die("SCP-002 (you became part of the furniture)"); return; }
        inLiving = true;
        infected = false;
        _livingEnd = Time.time + 20f;
        _nextLivingLine = Time.time + 6f;
        Networking.LocalPlayer.TeleportTo(livingArrive.position, livingArrive.rotation);
        if (stingSound != null) stingSound.Play();
        ShowFor("<color=#e05050>You step through the door. It closes behind you.</color>\nA cosy living room. The walls, the chairs, the lamp... all of it is flesh.", 6f);
    }

    public void SendToPocket()
    {
        if (!CanBeHurt() || pocketArrive == null) return;
        inPocket = true;
        infected = false;
        pocketGoodExit = Random.Range(0, 8);
        Networking.LocalPlayer.TeleportTo(pocketArrive.position, pocketArrive.rotation);
        if (stingSound != null) stingSound.Play();
        ShowFor("<color=#c08060>SCP-106 dragged you into its pocket dimension.</color>\nOne exit leads back to the facility. The others...", 7f);
    }

    public void PocketExit(int index)
    {
        if (!inPocket) return;
        if (index == pocketGoodExit)
        {
            inPocket = false;
            _safeUntil = Time.time + 3f;
            if (pocketEscape != null) Networking.LocalPlayer.TeleportTo(pocketEscape.position, pocketEscape.rotation);
            ShowFor("You crawl out of a crack in the wall.\nYou <b>escaped</b> the pocket dimension!", 5f);
        }
        else
        {
            inPocket = false;
            Die("SCP-106's pocket dimension");
        }
    }
}

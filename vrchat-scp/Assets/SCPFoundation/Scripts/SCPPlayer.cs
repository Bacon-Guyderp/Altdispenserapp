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
    public Transform lobbySpawn, medicalSpawn;
    public Transform[] classDSpawns;
    public Transform pocketArrive, pocketEscape;
    public AudioSource deathSound, stingSound;

    [HideInInspector] public bool classD;
    [HideInInspector] public bool sirenMuted;
    [HideInInspector] public bool hudHidden;
    [HideInInspector] public bool infected;
    [HideInInspector] public bool inPocket;
    [HideInInspector] public int pocketGoodExit;

    private float _msgUntil, _infectEnd, _safeUntil, _nextZoneCheck, _pillCooldown;
    private string _zone = "";
    private int _lastDeathFrame;

    // effects: one movement effect at a time ("speed", "jump", "slow"), plus SCP-714 while held
    private string _effect = "";
    private float _effectEnd, _sleepEnd, _nextRingCheck;
    private bool _ring, _sleeping;
    private float _baseWalk = 2f, _baseRun = 4f, _baseStrafe = 2f, _baseJump = 3f, _appliedMove = -1f, _appliedJump = -1f;

    void Start()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (lp != null)
        {
            _baseWalk = lp.GetWalkSpeed();
            _baseRun = lp.GetRunSpeed();
            _baseStrafe = lp.GetStrafeSpeed();
            _baseJump = lp.GetJumpImpulse();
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
            if (left <= 0f) { infected = false; Die("the Pestilence (SCP-049)"); }
            else status = "<color=#ff6060>INFECTED: take an SCP-500 pill  " + Mathf.CeilToInt(left) + " s</color>";
        }
        if (inPocket) status = "<color=#c08060>SCP-106's pocket dimension: pick an exit</color>";
        UpdateEffects(lp);
        if (status == "" && _effect != "") status = EffectText() + "  " + Mathf.CeilToInt(_effectEnd - Time.time) + " s";
        else if (status == "" && _ring) status = "<color=#7fd39a>SCP-714: drowsy, but protected from infection</color>";
        if (hudStatus != null && hudStatus.text != status) hudStatus.text = status;
        if (hudText != null && hudText.text != "" && Time.time > _msgUntil) hudText.text = "";

        bool show = !hudHidden && ((hudText != null && hudText.text != "") || status != "");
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
        if (z == "EZ") return "Entrance Zone";
        if (z == "LCZ") return "Light Containment Zone";
        if (z == "HCZ") return "Heavy Containment Zone";
        if (z == "PRISON") return "Class-D Containment Zone";
        if (z == "PD") return "???";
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
        else msg += "\nIt's warm and comforting.";
        ShowFor(msg, 5f);
    }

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
        return "";
    }

    private void UpdateEffects(VRCPlayerApi lp)
    {
        if (_effect != "" && Time.time > _effectEnd) _effect = "";
        if (Time.time > _nextRingCheck)
        {
            _nextRingCheck = Time.time + 0.5f;
            _ring = HeldItem("ring") != null;
        }
        float move = _effect == "speed" ? 1.6f : (_effect == "slow" ? 0.5f : 1f);
        if (_ring) move *= 0.6f;
        float jump = _effect == "jump" ? 2f : 1f;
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
        bool sleep = Time.time < _sleepEnd;
        if (sleep != _sleeping)
        {
            _sleeping = sleep;
            lp.Immobilize(sleep);
        }
    }

    // ------------------------------------------------------------------ roles and buttons

    public void JoinStaff()
    {
        classD = false;
        Show("You are <b>Foundation staff</b>.\nGrab a keycard from reception and pick a department.");
        Networking.LocalPlayer.TeleportTo(lobbySpawn.position, lobbySpawn.rotation);
    }

    public void JoinClassD()
    {
        classD = true;
        Transform t = ClassDSpawn();
        if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        ShowFor("You are <b>Class-D personnel</b> D-" + (9000 + Networking.LocalPlayer.playerId) +
                ".\nWait for staff to escort you to testing... or wait for a breach.", 7f);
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
        if (classD)
        {
            Transform t = ClassDSpawn();
            if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        }
    }

    // ------------------------------------------------------------------ keycards / held items

    /// <summary>The highest keycard level in your hands (0 = none).</summary>
    public int HeldLevel()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        int best = 0;
        for (int h = 0; h < 2; h++)
        {
            VRC_Pickup pk = lp.GetPickupInHand(h == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right);
            if (pk == null) continue;
            SCPKeycard c = pk.GetComponent<SCPKeycard>();
            if (c != null && c.level > best) best = c.level;
            SCPItem key = pk.GetComponent<SCPItem>();
            if (key != null && key.itemType == "key") best = 5;     // SCP-005 opens anything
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
        return Time.time > _safeUntil && !inPocket;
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
        Transform t = classD ? ClassDSpawn() : medicalSpawn;
        if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        if (deathSound != null) deathSound.Play();
        ShowFor("<color=#ff4040><b>YOU DIED</b></color>\nKilled by " + cause + ".\n<size=70%>" +
                (classD ? "Back to your cell, D-class." : "You wake up in the Medical Department.") + "</size>", 6f);
    }

    public void Infect()
    {
        if (infected || !CanBeHurt()) return;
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

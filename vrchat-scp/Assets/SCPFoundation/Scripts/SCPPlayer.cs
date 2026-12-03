using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Everything about *you*: your role (Foundation staff or Class-D), dying and respawning,
/// SCP-049's Pestilence, SCP-106's pocket dimension, the message display in front of your
/// eyes and your personal siren/message settings. Nothing here is synced.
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

    void Start()
    {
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
        Transform t = classD ? ClassDSpawn() : medicalSpawn;
        if (t != null) Networking.LocalPlayer.TeleportTo(t.position, t.rotation);
        if (deathSound != null) deathSound.Play();
        ShowFor("<color=#ff4040><b>YOU DIED</b></color>\nKilled by " + cause + ".\n<size=70%>" +
                (classD ? "Back to your cell, D-class." : "You wake up in the Medical Department.") + "</size>", 6f);
    }

    public void Infect()
    {
        if (infected || !CanBeHurt()) return;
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

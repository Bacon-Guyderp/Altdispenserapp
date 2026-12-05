using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// SCP-914 "The Clockwork". Put items in the Intake booth, turn the dial and press Refine.
/// About 8 seconds later:
///   Rough / Coarse  ground up: the item is gone (back where it came from)
///   1:1 / Fine      it comes out of the Output booth
///   Very Fine       it comes out... or comes apart (40%)
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCP914 : UdonSharpBehaviour
{
    public SCPFacility facility;
    public Vector3 intakeMin, intakeMax;    // world-space box inside the intake booth
    public Transform output;                // where refined items come out
    public Transform dialNeedle;
    public TextMeshPro dialLabel;
    public Transform[] gears;
    public AudioSource sound;
    public float runSeconds = 8f;

    [UdonSynced] public int setting = 2;
    [UdonSynced] public bool running;

    private string[] _names = { "ROUGH", "COARSE", "1:1", "FINE", "VERY FINE" };
    private SCPItem[] _pending = new SCPItem[16];
    private int _pendingCount;
    private float _spin;

    void Start() { ShowDial(); }

    public void DialLeft() { Turn(-1); }
    public void DialRight() { Turn(1); }

    private void Turn(int d)
    {
        if (running) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        setting = Mathf.Clamp(setting + d, 0, 4);
        RequestSerialization();
        ShowDial();
    }

    public void Run()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (running) { if (p != null) p.Show("SCP-914 is already running."); return; }
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        _pendingCount = 0;
        if (facility != null && facility.items != null)
            for (int i = 0; i < facility.items.Length && _pendingCount < _pending.Length; i++)
            {
                SCPItem c = facility.items[i];
                if (c == null || c.IsHeld()) continue;
                Vector3 q = c.transform.position;
                if (q.x < intakeMin.x || q.x > intakeMax.x || q.y < intakeMin.y || q.y > intakeMax.y || q.z < intakeMin.z || q.z > intakeMax.z) continue;
                Networking.SetOwner(Networking.LocalPlayer, c.gameObject);
                _pending[_pendingCount++] = c;
            }
        running = true;
        RequestSerialization();
        SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetRunFx");
        if (p != null) p.Show(_pendingCount > 0 ? "SCP-914 is refining " + _pendingCount + " item(s) on <b>" + _names[setting] + "</b>..."
                                                 : "SCP-914 runs on <b>" + _names[setting] + "</b>... but the intake booth is empty. (It refines items.)");
        SendCustomEventDelayedSeconds(nameof(Finish), runSeconds);
    }

    public void Finish()
    {
        for (int i = 0; i < _pendingCount; i++)
        {
            SCPItem c = _pending[i];
            if (c == null) continue;
            _pending[i] = null;
            if (setting <= 1 || (setting == 4 && Random.value < 0.4f)) { c.ResetHome(); continue; }
            Vector3 jitter = new Vector3((i % 4) * 0.12f - 0.18f, 0.05f * (i / 4), 0f);
            c.MoveTo(output.position + output.rotation * jitter, output.rotation);
        }
        _pendingCount = 0;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        running = false;
        RequestSerialization();
    }

    public void NetRunFx()
    {
        if (sound != null) sound.Play();
        _spin = runSeconds;
    }

    public override void OnDeserialization() { ShowDial(); }

    private void ShowDial()
    {
        setting = Mathf.Clamp(setting, 0, 4);
        if (dialLabel != null) dialLabel.text = _names[setting];
        if (dialNeedle != null) dialNeedle.localRotation = Quaternion.Euler(0f, 0f, 60f - 30f * setting);
    }

    void Update()
    {
        if (_spin <= 0f || gears == null) return;
        _spin -= Time.deltaTime;
        for (int i = 0; i < gears.Length; i++)
            if (gears[i] != null) gears[i].Rotate(0f, (i % 2 == 0 ? 90f : -120f) * Time.deltaTime, 0f, Space.Self);
    }
}

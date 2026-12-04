using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// An incident terminal: type an SCP number and press ENT to read its status.
/// Writing down SCP-2521's number (typing 2-5-2-1, Enter or not) brings it to whoever wrote it.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPKeypad : UdonSharpBehaviour
{
    public SCPFacility facility;
    public SCPEntity summon;                // SCP-2521
    public string code = "2521";
    public TextMeshPro display;
    private string _entry = "";

    public void K0() { Press("0"); }
    public void K1() { Press("1"); }
    public void K2() { Press("2"); }
    public void K3() { Press("3"); }
    public void K4() { Press("4"); }
    public void K5() { Press("5"); }
    public void K6() { Press("6"); }
    public void K7() { Press("7"); }
    public void K8() { Press("8"); }
    public void K9() { Press("9"); }

    public void Clear() { _entry = ""; Show("ENTER SCP NUMBER"); }

    public void Enter()
    {
        if (_entry == "") return;
        string id = _entry;
        _entry = "";
        if (facility != null && facility.entities != null)
            for (int i = 0; i < facility.entities.Length; i++)
            {
                SCPEntity e = facility.entities[i];
                if (e != null && e.scpId == id) { Show("<b>SCP-" + id + "</b>\n" + e.StateText()); return; }
            }
        Show("SCP-" + id + "\n<size=70%>no breach record</size>");
    }

    private void Press(string d)
    {
        if (_entry.Length >= 8) _entry = _entry.Substring(1);
        _entry += d;
        if (summon != null && _entry.EndsWith(code))
        {
            _entry = "";
            Show("<color=#ff3030>" + code + "</color>");
            summon.Summon();
            return;
        }
        Show("SCP-" + _entry + "_");
    }

    private void Show(string t) { if (display != null) display.text = t; }
}

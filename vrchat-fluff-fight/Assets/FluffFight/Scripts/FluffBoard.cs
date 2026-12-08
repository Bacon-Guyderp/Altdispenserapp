using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// The score board: every Fluffy's health, the totals, the biggest hit and your own stats.
/// Its Reset button heals every Fluffy, sends them all home to their beds and puts the gear back.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffBoard : UdonSharpBehaviour
{
    public FluffManager[] managers;
    public FluffyTarget[] fluffies;
    public TextMeshPro board;
    public GameObject[] resettable;     // weapons, guns and balls (each with VRCObjectSync)
    public TextMeshPro[] bloodLabels;   // on the Blood buttons
    public TextMeshPro[] graveTexts;    // the gravestones behind the house, same order as managers

    private bool _blood = true;

    private float _timer;

    void Update()
    {
        _timer -= Time.deltaTime;
        if (_timer > 0f || board == null || managers == null) return;
        _timer = 0.5f;

        int hits = 0, deaths = 0, myHits = 0, lastDied = 0;
        string lastKill = "";
        float best = 0f, myBest = 0f, myDamage = 0f;
        string bestBy = "", bestOn = "";
        string rows = "";
        for (int i = 0; i < managers.Length; i++)
        {
            FluffManager m = managers[i];
            if (m == null) continue;
            hits += m.totalHits;
            deaths += m.deaths;
            myHits += m.myHits;
            myDamage += m.myDamage;
            if (m.myBest > myBest) myBest = m.myBest;
            string name = m.fluffy != null ? m.fluffy.fluffName : "Fluffy";
            if (m.bestHit > best) { best = m.bestHit; bestBy = m.bestName; bestOn = name; }
            if (m.deaths > 0 && (lastKill == "" || m.diedMs - lastDied > 0))
            {
                lastDied = m.diedMs;
                lastKill = name + ", by " + m.killer;
            }
            if (graveTexts != null && i < graveTexts.Length && graveTexts[i] != null)
                graveTexts[i].text = "<b>" + name.ToUpper() + "</b>\n<size=80%>R.I.P.</size>\n<size=60%>" +
                    (m.deaths == 0 ? "not yet..." : "died " + m.deaths + (m.deaths == 1 ? " time" : " times")) + "</size>";
            string state = m.dead
                ? "<color=#ff5544>DEAD " + m.SecondsUntilRespawn() + "s</color>"
                : "<color=#7CFC7C>" + Mathf.CeilToInt(m.health) + "</color>";
            rows += (i % 2 == 0 ? "" : "     ") + name + " " + state + (i % 2 == 1 ? "\n" : "");
        }
        if (!rows.EndsWith("\n")) rows += "\n";
        string bestLine = best > 0f ? Mathf.RoundToInt(best) + " on " + bestOn + " by " + bestBy : "-";
        board.text =
            "<size=130%><b>FLUFF FIGHT</b></size>\n" +
            rows +
            "Hits " + hits + "    Deaths " + deaths + "\n" +
            "Last kill  " + (lastKill == "" ? "-" : lastKill) + "\n" +
            "Biggest hit  " + bestLine + "\n" +
            "<color=#ffd84a>You: " + myHits + " hits, " + Mathf.RoundToInt(myDamage) + " damage, best " + Mathf.RoundToInt(myBest) + "</color>";
    }

    /// <summary>Blood on/off, for you only (everyone picks their own).</summary>
    public void ToggleBlood()
    {
        _blood = !_blood;
        if (fluffies != null)
            foreach (FluffyTarget f in fluffies) if (f != null) f.SetBlood(_blood);
        if (bloodLabels != null)
            foreach (TextMeshPro t in bloodLabels) if (t != null) t.text = _blood ? "Blood: ON" : "Blood: OFF";
    }

    public void ResetAll()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (!Utilities.IsValid(me)) return;
        if (managers != null)
            foreach (FluffManager m in managers) if (m != null) m.ResetHealth();
        if (fluffies != null)
            foreach (FluffyTarget f in fluffies) if (f != null) f.SnapHome();
        if (resettable == null) return;
        foreach (GameObject go in resettable)
        {
            if (!Utilities.IsValid(go)) continue;
            VRC_Pickup p = (VRC_Pickup)go.GetComponent(typeof(VRC_Pickup));
            if (p != null && p.IsHeld) continue;    // don't yank things out of people's hands
            VRCObjectSync s = (VRCObjectSync)go.GetComponent(typeof(VRCObjectSync));
            if (s == null) continue;
            Networking.SetOwner(me, go);
            s.Respawn();
        }
        _timer = 0f;
    }
}

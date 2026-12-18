using System;
using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>The "Today at the lodge" board: what's on now and what's next, by your own clock.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeSchedule : UdonSharpBehaviour
{
    public string[] events;
    public string[] places;
    public float[] startHours;     // 13.5 = 1:30 pm
    public float[] lengthHours;
    public TextMeshPro display;

    float nextUpdate;

    void Update()
    {
        if (Time.time < nextUpdate) return;
        nextUpdate = Time.time + 20f;
        DateTime now = DateTime.Now;
        float h = now.Hour + now.Minute / 60f;
        string text = "<b>Today at the lodge</b>  <size=70%>" + now.ToString("dddd h:mm tt") + "</size>\n<size=70%>Free for every guest. No sign-up needed.</size>\n\n";
        for (int i = 0; i < events.Length; i++)
        {
            float s = startHours[i], e = s + lengthHours[i];
            string when = Clock(s);
            string tag;
            if (h >= s && h < e) tag = "<color=#7be07b>Happening now</color>";
            else if (h < s) tag = "<color=#ffd23f>Coming up</color>";
            else tag = "<color=#9aa3a9>Done for today</color>";
            text += when + "  <b>" + events[i] + "</b>  " + tag + "\n<size=70%>" + places[i] + "</size>\n";
        }
        if (display != null) display.text = text;
    }

    string Clock(float hours)
    {
        int hh = (int)hours;
        int mm = Mathf.RoundToInt((hours - hh) * 60f);
        int h12 = hh % 12 == 0 ? 12 : hh % 12;
        return h12 + ":" + mm.ToString("00") + (hh < 12 ? " am" : " pm");
    }
}

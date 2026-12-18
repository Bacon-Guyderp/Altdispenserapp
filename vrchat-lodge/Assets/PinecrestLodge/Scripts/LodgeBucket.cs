using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>The giant tipping bucket on top of the water fort. It fills, wobbles, then dumps
/// on everyone below every few minutes, on the server clock so all players see the same dump.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeBucket : UdonSharpBehaviour
{
    public Transform pivot;
    public GameObject curtain;
    public TextMeshPro countdown;
    public float period = 240f;

    int lastShown = -1;

    void Update()
    {
        double now = Networking.GetServerTimeInSeconds();
        long n = (long)(now / period);
        float t = (float)(now - n * (double)period);
        float left = period - t;
        float angle;
        if (left > 12f) angle = 0f;                                         // filling
        else if (left > 6f) angle = Mathf.Sin(t * 9f) * (12f - left) * 1.2f;  // wobbling
        else if (left > 4f) angle = Mathf.Lerp(0f, 135f, (6f - left) / 2f);   // tipping
        else angle = 135f;                                                  // pouring
        if (t < 5f) angle = Mathf.Lerp(135f, 0f, t / 5f);                    // swinging back up
        if (pivot != null) pivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
        if (curtain != null)
        {
            bool pour = left < 4.5f || t < 2.5f;
            if (curtain.activeSelf != pour) curtain.SetActive(pour);
        }
        if (countdown != null)
        {
            int s = Mathf.CeilToInt(left);
            if (s != lastShown)
            {
                lastShown = s;
                countdown.text = left < 6f ? "Here it comes!" : "Bucket tips in " + (s / 60) + ":" + (s % 60).ToString("00");
            }
        }
    }
}

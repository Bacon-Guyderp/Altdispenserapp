using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Persistence;
using VRC.SDKBase;

/// <summary>
/// A per-player graphics menu for your world, with Low, Medium and High presets, a mirror toggle and
/// optional adaptive quality that steps down when the frame rate drops and back up when there's headroom.
/// Each player's choice is local and saved between visits (VRChat persistence).
///
/// Hook buttons (FPSBoosterButton) to these events: SetLow, SetMedium, SetHigh, NextPreset,
/// ToggleAdaptive, CycleMirror, MirrorOff, MirrorLow, MirrorHigh.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FPSBoosterQualityMenu : UdonSharpBehaviour
{
    public const int LOW = 0, MEDIUM = 1, HIGH = 2;

    [Header("Defaults")]
    [Tooltip("0 = Low, 1 = Medium, 2 = High. Used until the player picks one.")]
    [Range(0, 2)] public int defaultPreset = HIGH;
    [Tooltip("Lower quality automatically when the frame rate drops.")]
    public bool adaptiveByDefault = true;

    [Header("What each preset changes")]
    [Tooltip("Distance cullers to scale. Their distance is multiplied by the matching Culler Scales entry.")]
    public FPSBoosterDistanceCuller[] cullers;
    [Tooltip("Cull distance multiplier for Low, Medium, High.")]
    public float[] cullerScales = { 0.5f, 0.75f, 1f };
    [Tooltip("Realtime lights. Shadows are off on Low and hard on Medium. High keeps them as set in the scene.")]
    public Light[] shadowLights;
    [Tooltip("Only on for Medium and High: extra props, foliage, particles, and so on.")]
    public GameObject[] mediumAndHighOnly;
    [Tooltip("Only on for High: post-processing volumes, expensive effects, and so on.")]
    public GameObject[] highOnly;
    [Tooltip("Only on for Low: cheap stand-ins, such as a flat backdrop instead of the real skyline.")]
    public GameObject[] lowOnly;

    [Header("Mirror (always off when a player joins)")]
    [Tooltip("Mirror that reflects players only (Reflect Layers: Player, MirrorReflection).")]
    public GameObject mirrorLow;
    [Tooltip("Mirror that reflects the whole world.")]
    public GameObject mirrorHigh;

    [Header("Adaptive quality")]
    public float targetFpsVR = 72f;
    public float targetFpsDesktop = 60f;
    [Tooltip("Seconds below 85% of the target before stepping down.")]
    public int secondsBeforeStepDown = 5;
    [Tooltip("Seconds at the target before trying one step up again. Doubles each time a step up fails.")]
    public int secondsBeforeStepUp = 30;

    [Header("Display (optional)")]
    public TextMeshPro statusText;

    const string KEY_PRESET = "fpsbooster_preset";
    const string KEY_ADAPTIVE = "fpsbooster_adaptive";

    int _userPreset;   // what the player picked
    int _preset;       // what is applied now (can be lower than the pick when adaptive)
    bool _adaptive;
    int _mirror;       // 0 off, 1 low, 2 high
    LightShadows[] _origShadows;

    float _fps;
    int _lastFrame;
    float _lastTime;
    int _lowSecs, _goodSecs, _upDelay, _secsSinceStepUp = 9999;

    void Start()
    {
        int n = shadowLights == null ? 0 : shadowLights.Length;
        _origShadows = new LightShadows[n];
        for (int i = 0; i < n; i++) if (shadowLights[i] != null) _origShadows[i] = shadowLights[i].shadows;

        _userPreset = Mathf.Clamp(defaultPreset, LOW, HIGH);
        _preset = _userPreset;
        _adaptive = adaptiveByDefault;
        _upDelay = secondsBeforeStepUp;
        _mirror = 0;

        ApplyPreset();
        ApplyMirror();
        _lastFrame = Time.frameCount;
        _lastTime = Time.unscaledTime;
        SendCustomEventDelayedSeconds(nameof(_Tick), 1f);
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        int p;
        bool a;
        if (PlayerData.TryGetInt(player, KEY_PRESET, out p)) { _userPreset = Mathf.Clamp(p, LOW, HIGH); _preset = _userPreset; }
        if (PlayerData.TryGetBool(player, KEY_ADAPTIVE, out a)) _adaptive = a;
        ApplyPreset();
    }

    // ------------------------------------------------------------------ button events

    public void SetLow() { PickPreset(LOW); }
    public void SetMedium() { PickPreset(MEDIUM); }
    public void SetHigh() { PickPreset(HIGH); }
    public void NextPreset() { PickPreset((_userPreset + 1) % 3); }

    public void ToggleAdaptive()
    {
        _adaptive = !_adaptive;
        if (!_adaptive) _preset = _userPreset;
        ResetAdaptive();
        PlayerData.SetBool(KEY_ADAPTIVE, _adaptive);
        ApplyPreset();
    }

    public void CycleMirror() { _mirror = (_mirror + 1) % 3; ApplyMirror(); }
    public void MirrorOff() { _mirror = 0; ApplyMirror(); }
    public void MirrorLow() { _mirror = 1; ApplyMirror(); }
    public void MirrorHigh() { _mirror = 2; ApplyMirror(); }

    void PickPreset(int p)
    {
        _userPreset = p;
        _preset = p;
        ResetAdaptive();
        PlayerData.SetInt(KEY_PRESET, p);
        ApplyPreset();
    }

    void ResetAdaptive()
    {
        _lowSecs = 0;
        _goodSecs = 0;
        _upDelay = secondsBeforeStepUp;
        _secsSinceStepUp = 9999;
    }

    // ------------------------------------------------------------------ applying

    void ApplyPreset()
    {
        if (cullers != null)
        {
            float scale = (cullerScales != null && _preset < cullerScales.Length) ? cullerScales[_preset] : 1f;
            for (int i = 0; i < cullers.Length; i++) if (cullers[i] != null) cullers[i].distanceScale = scale;
        }

        if (shadowLights != null)
        {
            for (int i = 0; i < shadowLights.Length; i++)
            {
                Light l = shadowLights[i];
                if (l == null) continue;
                LightShadows orig = _origShadows[i];
                if (_preset == LOW) l.shadows = LightShadows.None;
                else if (_preset == MEDIUM) l.shadows = orig == LightShadows.None ? LightShadows.None : LightShadows.Hard;
                else l.shadows = orig;
            }
        }

        SetAll(lowOnly, _preset == LOW);
        SetAll(mediumAndHighOnly, _preset >= MEDIUM);
        SetAll(highOnly, _preset == HIGH);
        UpdateText();
    }

    void ApplyMirror()
    {
        if (mirrorLow != null) mirrorLow.SetActive(_mirror == 1);
        if (mirrorHigh != null) mirrorHigh.SetActive(_mirror == 2);
        UpdateText();
    }

    void SetAll(GameObject[] list, bool on)
    {
        if (list == null) return;
        for (int i = 0; i < list.Length; i++) if (list[i] != null && list[i].activeSelf != on) list[i].SetActive(on);
    }

    // ------------------------------------------------------------------ adaptive quality, once a second

    public void _Tick()
    {
        SendCustomEventDelayedSeconds(nameof(_Tick), 1f);

        float now = Time.unscaledTime;
        float dt = now - _lastTime;
        if (dt > 0f) _fps = (Time.frameCount - _lastFrame) / dt;
        _lastFrame = Time.frameCount;
        _lastTime = now;

        if (_adaptive) Adapt();
        UpdateText();
    }

    void Adapt()
    {
        VRCPlayerApi local = Networking.LocalPlayer;
        float target = (local != null && local.IsUserInVR()) ? targetFpsVR : targetFpsDesktop;
        _secsSinceStepUp++;

        if (_fps < target * 0.85f) { _lowSecs++; _goodSecs = 0; }
        else if (_fps >= target * 0.97f) { _goodSecs++; _lowSecs = 0; }
        else { _lowSecs = 0; _goodSecs = 0; }

        if (_lowSecs >= secondsBeforeStepDown)
        {
            _lowSecs = 0;
            // If we only just stepped up, that was too much: wait longer before the next try.
            if (_secsSinceStepUp < 20) _upDelay = Mathf.Min(_upDelay * 2, 300);

            if (_mirror == 2) { _mirror = 1; ApplyMirror(); }    // the world mirror is the most expensive thing
            else if (_preset > LOW) { _preset--; ApplyPreset(); }
            return;
        }

        if (_goodSecs >= _upDelay && _preset < _userPreset)
        {
            _goodSecs = 0;
            _preset++;
            _secsSinceStepUp = 0;
            ApplyPreset();
        }
    }

    void UpdateText()
    {
        if (statusText == null) return;
        string s = "Quality: " + PresetName(_userPreset);
        if (_adaptive && _preset != _userPreset) s += " (auto: " + PresetName(_preset) + ")";
        s += "\nAuto-adjust: " + (_adaptive ? "On" : "Off");
        s += "\nMirror: " + (_mirror == 0 ? "Off" : _mirror == 1 ? "Players only" : "Full");
        s += "\n" + Mathf.RoundToInt(_fps) + " FPS";
        statusText.text = s;
    }

    string PresetName(int p)
    {
        if (p == LOW) return "Low";
        if (p == MEDIUM) return "Medium";
        return "High";
    }
}

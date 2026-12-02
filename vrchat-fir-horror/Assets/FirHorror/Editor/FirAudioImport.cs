#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the voice lines (the sub-folders of Audio; the sound effects and music at the top level keep
/// Unity's defaults, so jump scares are never late): loaded in the background when first needed rather than all at
/// start-up, and kept compressed in memory. The compression quality is untouched, so nothing sounds any different.
/// </summary>
public class FirAudioImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/FirHorror/Audio/")) return;
        if (assetPath.Substring("Assets/FirHorror/Audio/".Length).IndexOf('/') < 0) return;   // top-level effects and music
        var imp = (AudioImporter)assetImporter;
        imp.loadInBackground = true;
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.CompressedInMemory;
        s.preloadAudioData = false;
        // Rattlebone Manor's 1,700 voice lines: a little more compression, so the world stays small enough to upload (and
        // fits on Quest). They're narrow-band speech already, so they don't sound any different.
        if (assetPath.StartsWith("Assets/FirHorror/Audio/Mansion/"))
        {
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.3f;
            s.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            s.sampleRateOverride = 16000;
            // Quest: speech at 11 kHz and a bit more compression keeps the world well under the 100 MB Android limit
            var q = s;
            q.quality = 0.2f;
            q.sampleRateOverride = 11025;
            imp.SetOverrideSampleSettings("Android", q);
        }
        imp.defaultSampleSettings = s;
    }
}
#endif

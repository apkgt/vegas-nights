using UnityEditor;
using UnityEngine;

// Import settings for the Blender FBX files in Assets/Models.
public class VegasModelImport : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.Contains("/Models/")) return;
        var mi = (ModelImporter)assetImporter;
        mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = true;
        mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false; mi.importVisibility = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.importNormals = ModelImporterNormals.Import; mi.isReadable = true;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.indexFormat = ModelImporterIndexFormat.Auto;
        bool human = assetPath.Contains("human_");
        mi.importAnimation = human;
        mi.animationType = human ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.Contains("/Models/human_")) return;
        var mi = (ModelImporter)assetImporter;
        var clips = mi.defaultClipAnimations;
        foreach (var c in clips) { c.wrapMode = WrapMode.Loop; c.loopTime = true; }
        mi.clipAnimations = clips;
    }
}

// Recordings in Resources/Sfx: short ones ready in memory, long beds kept compressed.
public class VegasAudioImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (assetPath.Contains("/Resources/Voices/")) { var vi = (AudioImporter)assetImporter; var v = vi.defaultSampleSettings; v.compressionFormat = AudioCompressionFormat.Vorbis; v.quality = .42f; v.loadType = AudioClipLoadType.CompressedInMemory; v.preloadAudioData = false; vi.defaultSampleSettings = v; vi.forceToMono = true; vi.loadInBackground = false; return; }
        if (!assetPath.Contains("/Resources/Sfx/")) return; var ai = (AudioImporter)assetImporter; long size = new System.IO.FileInfo(assetPath).Length; var s = ai.defaultSampleSettings;
        s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = size > 1500000 ? .5f : .7f; s.loadType = size > 900000 ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad; s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = true; ai.defaultSampleSettings = s; ai.loadInBackground = false;
    }
}

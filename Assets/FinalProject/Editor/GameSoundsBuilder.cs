using System;
using System.Collections.Generic;
using FinalProject.Players;
using UnityEditor;
using UnityEngine;

namespace FinalProject.Editor
{
    /// <summary>
    /// Adds <see cref="GameSounds"/> (Task 33) to an object and fills its clips from
    /// Assets/FinalProject/Audio: one file per <see cref="GameSound"/> value, named exactly like it
    /// (Music.mp3, CountdownTick.wav, ...; .wav, .ogg, .mp3 or .aif). A missing file leaves that sound
    /// silent and is listed in the log. Music is imported as Streaming (long file, little memory).
    /// Called by FinalProjectSceneBuilder.Build.
    /// </summary>
    public static class GameSoundsBuilder
    {
        public const string AudioFolder = "Assets/FinalProject/Audio";
        static readonly string[] k_Extensions = { ".wav", ".ogg", ".mp3", ".aif", ".aiff" };

        public static void AddTo(GameObject host)
        {
            var names = Enum.GetNames(typeof(GameSound));
            var clips = new AudioClip[names.Length];
            var missing = new List<string>();
            for (var i = 0; i < names.Length; i++)
            {
                clips[i] = FindClip(names[i]);
                if (clips[i] == null)
                    missing.Add(names[i]);
            }

            var sounds = host.AddComponent<GameSounds>();
            var so = new SerializedObject(sounds);
            var array = so.FindProperty("m_Clips");
            array.arraySize = clips.Length;
            for (var i = 0; i < clips.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log($"[GameSoundsBuilder] {clips.Length - missing.Count} of {clips.Length} sounds found in {AudioFolder}" +
                      (missing.Count > 0 ? $"; silent until added: {string.Join(", ", missing)}." : "."));
        }

        static AudioClip FindClip(string name)
        {
            foreach (var extension in k_Extensions)
            {
                var path = $"{AudioFolder}/{name}{extension}";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null)
                    continue;
                if (name == nameof(GameSound.Music) && AssetImporter.GetAtPath(path) is AudioImporter importer)
                {
                    var settings = importer.defaultSampleSettings;
                    if (settings.loadType != AudioClipLoadType.Streaming)
                    {
                        settings.loadType = AudioClipLoadType.Streaming;
                        importer.defaultSampleSettings = settings;
                        importer.SaveAndReimport();
                        clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    }
                }
                return clip;
            }
            return null;
        }
    }
}

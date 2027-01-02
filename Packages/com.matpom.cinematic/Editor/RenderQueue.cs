using System;
using UnityEditor;
using UnityEngine;

namespace MatPom.Cinematic.Editor
{
    [Serializable]
    public sealed class RenderShot
    {
        public string id = "shot-01";
        public SceneAsset scene;
        public CinematicMode mode = CinematicMode.Film;
        [Min(1)] public int frames = 120;
        [Range(1, 120)] public int fps = 30;
        [Min(1)] public int width = 3840;
        [Min(1)] public int height = 2160;
        [Range(0, 120)] public int warmupFrames = 8;
    }

    [CreateAssetMenu(menuName = "Cinematic/Render Queue")]
    public sealed class RenderQueue : ScriptableObject
    {
        public CinematicProfiles profiles;
        public RenderShot[] shots = Array.Empty<RenderShot>();

        // One scene and identical capture parameters; only the assigned render profile differs.
        public static RenderShot[] ProfileBenchmarkShots(SceneAsset scene)
        {
            var modes = new[] { CinematicMode.Draft, CinematicMode.LookDev, CinematicMode.Film, CinematicMode.Photo };
            return Array.ConvertAll(modes, mode => new RenderShot
            {
                id = "benchmark-" + mode.ToString().ToLowerInvariant(),
                scene = scene, mode = mode, frames = 120, fps = 30,
                width = 1920, height = 1080, warmupFrames = 30
            });
        }
    }
}

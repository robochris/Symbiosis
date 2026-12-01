using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Shrunk
{
    /// <summary>
    /// Keeps the phone cool. The frame rate drops to 30 whenever nothing is moving (a menu, the pause screen, the
    /// results) and all the time with the battery saver on; on a phone the glow is drawn at a lower resolution, which
    /// looks the same at that size and costs a fraction as much.
    /// </summary>
    public class Performance : MonoBehaviour
    {
        static Performance _instance;
        int _rate = -1;

        /// <summary>The frame rate being asked for right now, for tests.</summary>
        public static int Rate => _instance != null ? _instance._rate : Application.targetFrameRate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("Performance");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Performance>();
            SceneManager.sceneLoaded += (scene, mode) => Lighten();
            Lighten();
        }

        void Update()
        {
            // Nothing moves behind a menu: half the frames will do.
            bool still = Time.timeScale == 0f || PauseMenu.IsOpen || FloorResults.IsOpen || InfoScreen.IsOpen;
            int rate = still || GameSettings.BatterySaver ? 30 : 60;
            if (rate == _rate) return;
            _rate = rate;
            Application.targetFrameRate = rate;
        }

        // On a phone: the glow at quarter resolution with fewer passes, and the plain blur.
        static void Lighten()
        {
            if (!Application.isMobilePlatform) return;
            foreach (var volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                var profile = volume.sharedProfile;
                if (profile == null || !profile.TryGet(out Bloom bloom)) continue;
                bloom.highQualityFiltering.overrideState = true;
                bloom.highQualityFiltering.value = false;
                bloom.downscale.overrideState = true;
                bloom.downscale.value = BloomDownscaleMode.Quarter;
                bloom.maxIterations.overrideState = true;
                bloom.maxIterations.value = Mathf.Min(bloom.maxIterations.value, 4);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shrunk
{
    /// <summary>
    /// Words placed in the world. Unity's own text material draws on top of everything, so signs and labels could be
    /// read through walls (backwards, from behind). This one hides them behind whatever is in front, like any object.
    /// Text made in code asks for it; text already in a scene is switched over as the scene opens.
    /// </summary>
    public static class WorldText
    {
        static Shader _shader;
        static readonly Dictionary<Font, Material> Made = new Dictionary<Font, Material>();

        /// <summary>The material for words in the world in this font.</summary>
        public static Material Material(Font font)
        {
            if (font == null) return null;
            if (_shader == null) _shader = Resources.Load<Shader>("Shaders/WorldText");
            if (_shader == null || !_shader.isSupported) return font.material;
            if (Made.TryGetValue(font, out var material) && material != null)
            {
                material.mainTexture = font.material.mainTexture;
                return material;
            }
            material = new Material(font.material) { name = font.name + " (world)", shader = _shader };
            Made[font] = material;
            return material;
        }

        /// <summary>Switches every piece of world text in the open scenes over.</summary>
        public static void Fix(TextMesh text)
        {
            if (text == null || text.font == null) return;
            var renderer = text.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            var current = renderer.sharedMaterial;
            if (current != null && current.shader != null && current.shader.name != "GUI/Text Shader") return;
            renderer.sharedMaterial = Material(text.font);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            Font.textureRebuilt -= OnRebuilt;
            Font.textureRebuilt += OnRebuilt;
            FixAll();
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode) => FixAll();

        // A dynamic font's texture can be remade as new letters are needed: keep ours on the new one.
        static void OnRebuilt(Font font)
        {
            if (Made.TryGetValue(font, out var material) && material != null) material.mainTexture = font.material.mainTexture;
        }

        static void FixAll()
        {
            foreach (var text in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Fix(text);
        }
    }
}

#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace EllenQA
{
    internal static class GameViewSetup
    {
        // Only the runner's explicit viewing mode may change the active editor tab.
        [InitializeOnLoadMethod]
        static void Register()
        {
            if (Application.isBatchMode) return;

            // Read options on entry rather than at editor startup. The selected
            // job can change between two consecutive runs, even without a reload.
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode &&
                    OriginalSceneTests.LaunchArguments.Contains("-ellenShowGame"))
                    EditorApplication.delayCall += FocusGameView;
            };
        }

        static void FocusGameView()
        {
            if (!EditorApplication.isPlaying) return;
            // GameView is an internal editor type. Reuse the user's tab and layout.
            var type = TypeCache.GetTypesDerivedFrom<EditorWindow>()
                .FirstOrDefault(t => t.FullName == "UnityEditor.GameView");
            if (type == null)
            {
                Debug.LogWarning("ELLEN_QA VIEW GameView unavailable. Select the Game tab manually.");
                return;
            }

            var game = EditorWindow.GetWindow(type, false, null, true);
            game.Focus();
            Debug.Log($"ELLEN_QA VIEW GameView focused={EditorWindow.focusedWindow == game} size={game.position.size}");
        }
    }
}
#endif

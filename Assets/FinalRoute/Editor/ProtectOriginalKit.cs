using System;
using UnityEditor;

// Exclude kit files from the editor save queue, including automatic saves at build time.
internal sealed class QAProtectOriginalKit : AssetModificationProcessor {
    static string[] OnWillSaveAssets(string[] paths) => Array.IndexOf(Environment.GetCommandLineArgs(),"-qaTestOutput") < 0 ? paths :
        Array.FindAll(paths, path=>!path.StartsWith("Assets/2DGamekit/",StringComparison.OrdinalIgnoreCase));
}

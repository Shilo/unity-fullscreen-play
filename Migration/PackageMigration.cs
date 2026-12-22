using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Shilo.FullscreenPlay.Migration.Editor
{
    /// <summary>
    /// Replaces com.shilo.fullscreen-play with dev.shilogic.fullscreen-play.
    /// Older versions update to the repository root, which keeps the old ID so
    /// that Unity upgrades them in place. Installing the new ID next to the old
    /// one would break compilation, because both contain the same assembly.
    /// </summary>
    [InitializeOnLoad]
    internal static class PackageMigration
    {
        private const string OldName = "com.shilo.fullscreen-play";
        private const string NewName = "dev.shilogic.fullscreen-play";
        private const string NewUrl = "https://github.com/Shilo/unity-fullscreen-play.git?path=/Package";
        private const string AttemptedKey = "FullscreenPlay.MigrationAttempted";

        private static AddAndRemoveRequest s_Request;

        static PackageMigration()
        {
            // Never edit the manifest from a build server.
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += Migrate;
        }

        private static void Migrate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            // One attempt per editor session, so a failure (e.g. offline) does
            // not repeat on every domain reload.
            if (SessionState.GetBool(AttemptedKey, false)) return;

            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                typeof(PackageMigration).Assembly);
            if (package == null || package.name != OldName || package.source != PackageSource.Git) return;

            SessionState.SetBool(AttemptedKey, true);

            // One request, so the project never contains both packages.
            s_Request = Client.AddAndRemove(
                new[] { NewUrl + "#v" + package.version },
                new[] { OldName });
            EditorApplication.update += OnRequestComplete;
        }

        private static void OnRequestComplete()
        {
            if (!s_Request.IsCompleted) return;
            EditorApplication.update -= OnRequestComplete;

            if (s_Request.Status == StatusCode.Failure)
            {
                Debug.LogWarning(
                    $"[Fullscreen Play] Could not move to {NewName}: {s_Request.Error.message}\n" +
                    $"In Packages/manifest.json, replace the \"{OldName}\" line with " +
                    $"\"{NewName}\": \"{NewUrl}\"");
                return;
            }

            Debug.Log($"[Fullscreen Play] Replaced {OldName} with {NewName}.");
        }
    }
}

using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Tells whether an asset file still has the content Unity imported.
    /// Why: ImportAsset replaces the loaded objects even when the file is unchanged, which discards edits that are
    /// not saved yet, and Unity exposes the hash of the imported content only internally.
    /// </summary>
    public static class ImportedSourceHashBridge
    {
        private const string FastHashTypeName = "UnityEditor.Build.Content.UnifiedBuildPipelineInternalApi";
        private const string FastHashMethodName = "X3HashData";

        /// <summary>
        /// Whether the content is what Unity last imported for the asset. False for a GUID Unity does not know.
        /// </summary>
        public static bool IsImportedContent(string assetGuid, byte[] content)
        {
            if (string.IsNullOrEmpty(assetGuid))
            {
                throw new ArgumentException("An asset GUID is required.", nameof(assetGuid));
            }

            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            Hash128 importedHash = AssetDatabase.GetSourceAssetFileHash(assetGuid);
            return importedHash == Hash128.Compute(content) || importedHash == ComputeFastHash(content);
        }

        /// <summary>
        /// Computes the hash Unity 6000.5 and later store for asset files; earlier versions store the one Hash128 computes.
        /// Returns an empty hash, which matches no imported file, when this Unity version does not have it.
        /// </summary>
        private static Hash128 ComputeFastHash(byte[] content)
        {
            // Reached through reflection, because Unity keeps it for its own tests: a direct call would stop the
            // whole package from compiling on a version without it.
            MethodInfo method = typeof(AssetDatabase).Assembly.GetType(FastHashTypeName)
                ?.GetMethod(FastHashMethodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null || content.Length == 0)
            {
                return default;
            }

            GCHandle handle = GCHandle.Alloc(content, GCHandleType.Pinned);
            try
            {
                return (Hash128)method.Invoke(null, new object[] { handle.AddrOfPinnedObject(), (ulong)content.Length });
            }
            finally
            {
                handle.Free();
            }
        }
    }
}

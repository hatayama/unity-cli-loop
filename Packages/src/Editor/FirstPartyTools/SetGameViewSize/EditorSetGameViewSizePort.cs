using System.Globalization;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Live Editor implementation of <see cref="ISetGameViewSizePort"/> on top of the internal bridge
    /// and public Editor APIs.
    /// </summary>
    internal sealed class EditorSetGameViewSizePort : ISetGameViewSizePort
    {
        // One key per platform group, because each group keeps its own selected entry.
        private const string RememberedSelectionKeyPrefix =
            "io.github.hatayama.uloopmcp.setGameViewSize.previousSelection.";

        private const string OpenedGameViewKey = "io.github.hatayama.uloopmcp.setGameViewSize.openedGameView";

        public PlayModeViewKind GetMainViewKind()
        {
            return PlayModeViewSwitchBridge.GetMainViewKind();
        }

        public (uint Width, uint Height) GetRenderingResolution()
        {
            Debug.Assert(
                GetMainViewKind() != PlayModeViewKind.None,
                "a Play Mode view must exist; reading would open one otherwise");
            PlayModeWindow.GetRenderingResolution(out uint width, out uint height);
            return (width, height);
        }

        public void ApplyCustomResolution(uint width, uint height)
        {
            PlayModeViewKind kind = GetMainViewKind();
            Debug.Assert(
                kind == PlayModeViewKind.GameView || kind == PlayModeViewKind.None,
                "custom resolution applies only to a Game View");
            GameViewSizeListBridge.ApplyCustomSize(width, height, SetGameViewSizeUseCase.OwnedSizeBaseName);
        }

        public string GetSelectedSizeDisplayText()
        {
            return GameViewSizeListBridge.GetSelectedSizeDisplayText();
        }

        public string GetSelectedSizeBaseText()
        {
            return GameViewSizeListBridge.GetSelectedSizeBaseText();
        }

        public int RemoveOwnedSizes()
        {
            return GameViewSizeListBridge.RemoveCustomSizes(SetGameViewSizeUseCase.OwnedSizeBaseName);
        }

        public bool TrySelectSize(string displayText)
        {
            return GameViewSizeListBridge.TrySelectSize(displayText);
        }

        public string SelectFirstSize()
        {
            return GameViewSizeListBridge.SelectFirstSize();
        }

        public string ReadRememberedSelection()
        {
            string remembered = SessionState.GetString(RememberedSelectionKey(), string.Empty);
            return string.IsNullOrEmpty(remembered) ? null : remembered;
        }

        public void RememberSelection(string displayText)
        {
            SessionState.SetString(RememberedSelectionKey(), displayText);
        }

        public void ClearRememberedSelection()
        {
            SessionState.SetString(RememberedSelectionKey(), string.Empty);
        }

        public bool CanCloseToWindowlessSize()
        {
            // Asked with no view, because that is the state closing the window leaves behind.
            return WindowlessPlayModeViewSize.IsKeptHere(
                Application.isBatchMode,
                Application.platform,
                PlayModeViewKind.None,
                SystemInfo.graphicsDeviceType);
        }

        public string GetMainViewIdentity()
        {
            EditorWindow window = PlayModeViewSwitchBridge.GetMainViewWindow();
            // Why a string: Unity 6000.4 identifies objects by EntityId instead of an int, and a string holds either.
#if UNITY_6000_4_OR_NEWER
            return window.GetEntityId().ToString();
#else
            return window.GetInstanceID().ToString(CultureInfo.InvariantCulture);
#endif
        }

        public string ReadOpenedGameView()
        {
            string opened = SessionState.GetString(OpenedGameViewKey, string.Empty);
            return string.IsNullOrEmpty(opened) ? null : opened;
        }

        public void RememberOpenedGameView(string identity)
        {
            Debug.Assert(!string.IsNullOrEmpty(identity), "identity must not be empty");
            SessionState.SetString(OpenedGameViewKey, identity);
        }

        public void ForgetOpenedGameView()
        {
            SessionState.EraseString(OpenedGameViewKey);
        }

        public void CloseMainView()
        {
            Debug.Assert(GetMainViewKind() == PlayModeViewKind.GameView, "only a Game View is closed");
            PlayModeViewSwitchBridge.GetMainViewWindow().Close();
        }

        private static string RememberedSelectionKey()
        {
            return RememberedSelectionKeyPrefix + GameViewSizeListBridge.GetCurrentGroupName();
        }
    }
}

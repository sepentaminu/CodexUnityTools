using UnityEditor;
using UnityEngine;

namespace CodexUnityTools
{
    internal static class CodexBridgeSettings
    {
        internal const int DefaultPort = 47831;
        private const string PortKey = "CodexUnityTools.Port";
        private const string TokenKey = "CodexUnityTools.Token";

        internal static int Port
        {
            get => EditorPrefs.GetInt(PortKey, DefaultPort);
            set => EditorPrefs.SetInt(PortKey, Mathf.Clamp(value, 1024, 65535));
        }

        internal static string Token
        {
            get
            {
                var token = SessionState.GetString(TokenKey, string.Empty);
                if (!string.IsNullOrEmpty(token)) return token;
                token = System.Guid.NewGuid().ToString("N");
                SessionState.SetString(TokenKey, token);
                return token;
            }
        }

        internal static void RegenerateToken() => SessionState.EraseString(TokenKey);
    }
}

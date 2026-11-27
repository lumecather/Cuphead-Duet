using UnityEngine;

namespace CupheadCoop
{
    public partial class CoopModManager
    {
        private bool showOptions;
        private GUIStyle headline, status, small;
        private static readonly Color Ink = new Color32(39,34,43,255);
        private static readonly Color Paper = new Color32(251,236,200,255);
        private static readonly Color Red = new Color32(167,54,47,255);
        private static readonly Color Gold = new Color32(242,179,69,255);

        private static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static GUIStyle LabelStyle(int size, Color color, bool bold)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontSize = size;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.normal.textColor = color;
            style.alignment = TextAnchor.MiddleLeft;
            return style;
        }

        private GUIStyle buttonText;
        private bool Button(Rect box, string label, Color color)
        {
            bool hover = box.Contains(Event.current.mousePosition);
            Fill(box, hover ? Color.Lerp(color, Color.white, 0.12f) : color);
            return GUI.Button(box, label, buttonText);
        }

        private void OnGUI()
        {
            if (!_showMenu || Transport == null || Sync == null) return;
            if (headline == null)
            {
                headline = LabelStyle(25, Paper, true);
                status = LabelStyle(16, Ink, true);
                small = LabelStyle(13, Ink, false);
                buttonText = LabelStyle(14, Color.white, true);
                buttonText.alignment = TextAnchor.MiddleCenter;
                buttonText.hover.textColor = Color.white;
                buttonText.active.textColor = Paper;
            }
            float height = showOptions ? 352 : 228;
            float scale = Mathf.Min(1f, Mathf.Min(Screen.width / 376f, Screen.height / (height + 24f)));
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            GUI.BeginGroup(new Rect(12,12,352,height));
            Fill(new Rect(0,0,352,height), Ink);
            Fill(new Rect(2,2,348,height-4), Paper);
            Fill(new Rect(2,2,348,54), Red);
            Fill(new Rect(2,56,348,4), Gold);
            GUI.Label(new Rect(15,4,260,48),"Cuphead  /  Дуэт",headline);
            if (Button(new Rect(299,13,40,30),"F9",Ink)) _showMenu = false;
            bool idle = Transport.Role == CoopRole.None;
            string state = idle ? "Игра вдвоём" : Transport.IsConnected
                ? "В игре · " + GetRemotePlayerDisplayName(false) : "Ожидание напарника";
            GUI.Label(new Rect(14,64,326,28),state,status);
            string detail = Transport.IsConnected ? Mathf.RoundToInt(Transport.LastRttMs) + " мс  ·  " +
                (Transport.Role == CoopRole.Host ? "Ты хост" : "Ты гость") : Transport.StatusMessage;
            if (!string.IsNullOrEmpty(Sync.LastVersionMismatchError)) detail = "Версии различаются. Обновите мод на обоих ПК.";
            GUI.Label(new Rect(14,91,325,24),detail,small);
            if (idle)
            {
                if (Button(new Rect(14,119,324,33),"Создать лобби Steam",Red)) Transport.HostSteamLobby();
                _lobbyCodeInput = GUI.TextField(new Rect(14,158,172,29),_lobbyCodeInput,24);
                if (string.IsNullOrEmpty(_lobbyCodeInput)) GUI.Label(new Rect(19,159,158,26),"Код лобби",GUI.skin.label);
                if (Button(new Rect(194,158,144,29),"Войти по коду",Ink))
                {
                    ulong id;
                    if (ulong.TryParse(_lobbyCodeInput.Trim(),out id)) Transport.JoinSteamLobby(id);
                }
            }
            else
            {
                bool lobby = Transport.UsingSteamP2P && Transport.CurrentLobbyId.IsValid();
                GUI.enabled = lobby;
                if (Button(new Rect(14,119,176,33),"Пригласить друга",Red)) Transport.InviteSteamFriend();
                if (Button(new Rect(197,119,141,33),Time.unscaledTime < _codeCopiedFeedbackUntil ? "Скопировано" : "Копировать код",Ink))
                {
                    GUIUtility.systemCopyBuffer = Transport.CurrentLobbyId.m_SteamID.ToString();
                    _codeCopiedFeedbackUntil = Time.unscaledTime + 2;
                }
                GUI.enabled = true;
                if (Button(new Rect(14,158,324,29),"Отключиться",Ink)) { Transport.Disconnect(); UpdateSteamRichPresence(true); }
            }
            if (GUI.Button(new Rect(12,195,132,24),showOptions ? "Свернуть  −" : "Настройки  +")) showOptions = !showOptions;
            GUI.Label(new Rect(214,194,130,24),CoopProtocol.ModVersion,small);
            if (showOptions)
            {
                GUI.Label(new Rect(14,229,250,24),"Прямое соединение · LAN",status);
                _ipInput = GUI.TextField(new Rect(14,258,190,26),_ipInput);
                _portInput = GUI.TextField(new Rect(209,258,83,26),_portInput,5);
                int port;
                GUI.enabled = idle && int.TryParse(_portInput,out port);
                int.TryParse(_portInput,out port);
                if (Button(new Rect(14,290,155,31),"Создать LAN",Ink)) Transport.HostUdp(port);
                if (Button(new Rect(180,290,158,31),"Войти в LAN",Ink)) Transport.JoinUdp(_ipInput,port);
                GUI.enabled = true;
            }
            GUI.EndGroup();
            GUI.matrix = previous;
            if (!_loggedMenuDraw && Event.current.type == EventType.Repaint)
            {
                _loggedMenuDraw = true;
                CupheadCoopBootstrapper.Log("Co-op overlay rendered");
            }
        }
    }
}

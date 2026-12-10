using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// The Action Log [G]. A newest-first record of meaningful actions (travel, elixirs, veils, chests,
    /// gemstones, sanctuaries, checkpoint returns) with relative times. It lives on the interface, so a checkpoint
    /// return never erases it; automatic HP changes, movement and menus are never recorded.
    /// </summary>
    public partial class GameInterface
    {
        public struct ActionEntry
        {
            public string icon, title, detail;
            public Color tint;
            public float time;
        }

        private readonly List<ActionEntry> actionLog = new List<ActionEntry>();
        private const int ActionLogLimit = 300;
        private const float ActionDuplicateWindow = .75f;
        public IReadOnlyList<ActionEntry> ActionLogEntries => actionLog;
        private float actionLogRefresh;

        public static readonly Color ActionTravel = new Color32(196, 182, 255, 255), ActionElixir = new Color32(150, 220, 255, 255),
            ActionHeal = new Color32(140, 230, 170, 255), ActionPoison = new Color32(255, 140, 170, 255), ActionGem = new Color32(255, 206, 96, 255),
            ActionCheckpoint = new Color32(255, 186, 120, 255);

        /// <summary>Records one action. An identical entry within a moment (repeated input, refreshes) is ignored.</summary>
        public void LogAction(string icon, string title, string detail = "", Color? tint = null)
        {
            float now = Time.realtimeSinceStartup;
            if (actionLog.Count > 0 && actionLog[0].title == title && actionLog[0].detail == detail && now - actionLog[0].time < ActionDuplicateWindow) return;
            actionLog.Insert(0, new ActionEntry { icon = icon, title = title, detail = detail ?? "", tint = tint ?? TextColor, time = now });
            if (actionLog.Count > ActionLogLimit) actionLog.RemoveAt(actionLog.Count - 1);
            if (screen == "actionLog") ActionLogScreen();
        }

        /// <summary>"Just now", "1 min ago", "5 mins ago", "1 hr ago", "2 hrs ago".</summary>
        public static string RelativeTime(float seconds)
        {
            int minutes = Mathf.FloorToInt(Mathf.Max(0, seconds) / 60f);
            if (minutes < 1) return "Just now";
            if (minutes < 60) return minutes == 1 ? "1 min ago" : $"{minutes} mins ago";
            int hours = minutes / 60;
            return hours == 1 ? "1 hr ago" : $"{hours} hrs ago";
        }

        public void ActionLogScreen()
        {
            Open("actionLog"); Teach("actionlog");
            Header("Actions", "Your journey so far, most recent first");
            Button("Close action log", overlay, "Close  [G / Esc]", 1430, 50, 390, 65, Close);
            if (actionLog.Count == 0)
            {
                var none = Text("Action log empty", overlay, "No actions recorded yet. Travel, elixirs, chests, gemstones and sanctuaries appear here.", 95, 240, 1730, 60, 28);
                none.color = Secondary;
                return;
            }
            Scroll(overlay, 95, 216, 1730, 800, out RectTransform content);
            const float row = 96, gap = 10;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < actionLog.Count; i++)
            {
                var e = actionLog[i];
                var panel = FramedPanel("Action entry", content, 0, i * (row + gap), 1700, row, Surface);
                var disc = Panel("Action icon disc", panel.transform, 20, 18, 60, 60, new Color(e.tint.r, e.tint.g, e.tint.b, .16f));
                disc.sprite = Circle; disc.raycastTarget = false;
                Icon(disc.transform, e.icon, 14, 14, 32, e.tint);
                var title = Text("Action title", panel.transform, e.title, 104, 12, 1300, 40, 27, true);
                title.textWrappingMode = TextWrappingModes.NoWrap; title.overflowMode = TextOverflowModes.Ellipsis;
                if (!string.IsNullOrEmpty(e.detail))
                {
                    var detail = Text("Action detail", panel.transform, e.detail, 104, 52, 1300, 34, 22);
                    detail.color = Secondary; detail.textWrappingMode = TextWrappingModes.NoWrap; detail.overflowMode = TextOverflowModes.Ellipsis;
                }
                var when = Text("Action time", panel.transform, RelativeTime(now - e.time), 1420, 0, 260, row, 22, false, TextAlignmentOptions.MidlineRight);
                when.color = Secondary;
            }
            content.sizeDelta = new Vector2(1700, actionLog.Count * (row + gap));
            actionLogRefresh = now;
        }

        /// <summary>Keeps the relative times current while the log is open (rebuilt about every 20 s, keeping the scroll).</summary>
        private void UpdateActionLog()
        {
            if (screen != "actionLog" || Time.realtimeSinceStartup - actionLogRefresh < 20f) return;
            actionLogRefresh = Time.realtimeSinceStartup;
            foreach (var t in overlay.GetComponentsInChildren<TMP_Text>())
                if (t.name == "Action time")
                {
                    int index = t.transform.parent.GetSiblingIndex();
                    if (index >= 0 && index < actionLog.Count) t.text = RelativeTime(actionLogRefresh - actionLog[index].time);
                }
        }
    }
}

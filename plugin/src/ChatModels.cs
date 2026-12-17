using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LilithMod;

internal enum ChatSpeaker
{
    User,
    Lilith,
    System
}

internal enum ChatOpenReason
{
    Command,
    LilithBubble
}

internal sealed record ChatCitation(string Title, string Url);

internal sealed record ChatMessage(
    ChatSpeaker Speaker,
    string Text,
    IReadOnlyList<ChatCitation>? Citations = null);

internal static class CompanionCitationParser
{
    public static IReadOnlyList<ChatCitation> Parse(JObject root)
    {
        var citations = new List<ChatCitation>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (root["citations"] is not JArray value)
        {
            return citations;
        }
        foreach (JToken item in value)
        {
            if (citations.Count >= 5)
            {
                break;
            }
            if (item is not JObject citation) continue;
            string url = citation["url"]?.Type == JTokenType.String ? citation["url"]!.ToString().Trim() : "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || !seen.Add(uri.AbsoluteUri))
            {
                continue;
            }
            string title = citation["title"]?.Type == JTokenType.String ? citation["title"]!.ToString().Trim() : "";
            citations.Add(new ChatCitation(
                title.Length > 160 ? title.Substring(0, 160) : title,
                uri.AbsoluteUri.Length > 500 ? uri.AbsoluteUri.Substring(0, 500) : uri.AbsoluteUri));
        }
        return citations;
    }
}

internal static class NoteConversationText
{
    private static readonly string[] SignatureTails =
    {
        "——莉莉丝",
        "——莉莉絲",
        "——リリス",
        "——Lilith",
        "—莉莉丝",
        "—莉莉絲",
        "—リリス",
        "—Lilith"
    };

    public static string Normalize(string text)
    {
        string normalized = text.Replace("\r", string.Empty).Trim();
        foreach (string tail in SignatureTails)
        {
            if (normalized.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
            {
                return normalized.Substring(0, normalized.Length - tail.Length).Trim();
            }
        }
        return normalized;
    }
}

internal static class ChatUiScale
{
    public static float Calculate(int screenHeight)
    {
        return Math.Max(0.85f, Math.Min(2.5f, screenHeight / 1080f));
    }

    public static float ClampUserScale(float scale)
    {
        return Math.Max(0.5f, Math.Min(2f, scale));
    }

    public static float FitPanelHeight(
        float canvasHeight,
        float userScale,
        float compactHeight,
        float expandedHeight,
        float safeMargin)
    {
        float available = (canvasHeight - safeMargin * 2f)
            / Math.Max(ClampUserScale(userScale), 0.01f);
        return Math.Max(compactHeight, Math.Min(expandedHeight, available));
    }
}

internal static class ChatPanelPlacement
{
    public static bool OverlapsCharacter(
        float panelLeft,
        float panelWidth,
        float userScale,
        float characterX,
        float clearance = 170f)
    {
        float panelRight = panelLeft + panelWidth * userScale;
        return characterX >= panelLeft - clearance
            && characterX <= panelRight + clearance;
    }

    public static float OppositeEdgeX(
        float characterX,
        float canvasWidth,
        float panelWidth,
        float userScale,
        float margin)
    {
        return characterX < canvasWidth * 0.5f
            ? Math.Max(margin, canvasWidth - panelWidth * userScale - margin)
            : margin;
    }

    public static float OppositeEdgeXInArea(
        float characterX,
        float areaLeft,
        float areaRight,
        float panelWidth,
        float userScale,
        float margin)
    {
        float left = areaLeft + margin;
        float right = Math.Max(left, areaRight - panelWidth * userScale - margin);
        float center = (areaLeft + areaRight) * 0.5f;
        return characterX < center ? right : left;
    }
}

internal interface IChatView : IDisposable
{
    bool IsVisible { get; }

    bool PointerOverPanel { get; }

    void Show(ChatOpenReason reason);

    void Hide();

    void SetMessages(IReadOnlyList<ChatMessage> messages);

    void AddMessage(ChatMessage message);

    void ClearMessages();

    void SetBusy(bool busy, string status = "");

    void Tick();
}

internal sealed class ChatViewModel
{
    private readonly List<ChatMessage> _messages = new();

    public IReadOnlyList<ChatMessage> Messages => _messages;

    public bool IsBusy { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public void ReplaceHistory(IReadOnlyList<CompanionHistoryMessage> history)
    {
        _messages.Clear();
        foreach (CompanionHistoryMessage item in history)
        {
            _messages.Add(new ChatMessage(
                item.Role == "assistant" ? ChatSpeaker.Lilith : ChatSpeaker.User,
                item.Content));
        }
    }

    public void MergeHistory(IReadOnlyList<CompanionHistoryMessage> history)
    {
        ChatMessage[] local = _messages.ToArray();
        ReplaceHistory(history);

        int maxOverlap = Math.Min(_messages.Count, local.Length);
        int overlap = 0;
        for (int candidate = maxOverlap; candidate > 0; candidate--)
        {
            bool matches = true;
            int serverStart = _messages.Count - candidate;
            for (int index = 0; index < candidate; index++)
            {
                if (!SameVisibleMessage(_messages[serverStart + index], local[index]))
                {
                    matches = false;
                    break;
                }
            }
            if (matches)
            {
                overlap = candidate;
                for (int index = 0; index < candidate; index++)
                {
                    if (local[index].Citations is { Count: > 0 })
                    {
                        int messageIndex = serverStart + index;
                        _messages[messageIndex] = _messages[messageIndex] with
                        {
                            Citations = local[index].Citations
                        };
                    }
                }
                break;
            }
        }
        for (int index = overlap; index < local.Length; index++)
        {
            _messages.Add(local[index]);
        }
    }

    private static bool SameVisibleMessage(ChatMessage left, ChatMessage right)
    {
        return left.Speaker == right.Speaker
            && string.Equals(left.Text, right.Text, StringComparison.Ordinal);
    }

    public void Add(
        ChatSpeaker speaker,
        string text,
        IReadOnlyList<ChatCitation>? citations = null)
    {
        string normalized = text.Trim();
        if (normalized.Length > 0)
        {
            _messages.Add(new ChatMessage(speaker, normalized, citations));
        }
    }

    public bool AddLilithIfNotLast(string text)
    {
        string normalized = text.Trim();
        if (normalized.Length == 0)
        {
            return false;
        }
        ChatMessage? last = _messages.Count > 0 ? _messages[_messages.Count - 1] : null;
        if (last is not null && last.Speaker == ChatSpeaker.Lilith && last.Text == normalized)
        {
            return false;
        }
        _messages.Add(new ChatMessage(ChatSpeaker.Lilith, normalized));
        return true;
    }

    public void Clear() => _messages.Clear();

    public void SetBusy(bool busy, string status = "")
    {
        IsBusy = busy;
        Status = status;
    }
}

internal sealed class ConversationSeedQueue
{
    private string? _pendingMessage;

    public bool Pending { get; private set; }

    public void Start()
    {
        Pending = true;
        _pendingMessage = null;
    }

    public bool TryQueue(string message)
    {
        if (!Pending)
        {
            return false;
        }
        _pendingMessage ??= message;
        return true;
    }

    public string? Complete()
    {
        Pending = false;
        string? result = _pendingMessage;
        _pendingMessage = null;
        return result;
    }

    public void Clear()
    {
        Pending = false;
        _pendingMessage = null;
    }
}

internal sealed class RuntimeChatState
{
    public static RuntimeChatState Shared { get; } = new();

    public ChatViewModel Model { get; } = new();

    public ConversationSeedQueue SeedQueue { get; } = new();

    public IChatView? View { get; set; }

    public void Reset()
    {
        View?.Dispose();
        View = null;
        Model.Clear();
        Model.SetBusy(false);
        SeedQueue.Clear();
    }
}
